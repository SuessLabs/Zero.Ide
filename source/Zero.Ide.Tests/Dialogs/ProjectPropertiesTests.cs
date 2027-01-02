// Copyright Xeno Innovations, Inc. 2026
// See the LICENSE file in the project root for more information.

using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Xml.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Moq;
using Prism.Commands;
using Zero.Ide.Addins;
using Zero.Ide.Core.Models;
using Zero.Ide.Core.Services;
using Zero.Ide.Docking;
using Zero.Ide.Extensibility.Build;
using Zero.Ide.Extensibility.Dialogs;
using Zero.Ide.Extensibility.Formatting;
using Zero.Ide.Extensibility.Projects;
using Zero.Ide.Services.Build;
using Zero.Ide.Services.Dialogs;
using Zero.Ide.Services.Execution;
using Zero.Ide.Services.Projects;
using Zero.Ide.Services.Workspace;
using Zero.Ide.Tests.Helpers;
using Zero.Ide.ViewModels;
using Zero.Ide.ViewModels.Editor;
using Zero.Ide.Views.ProjectProperties;
using Zero.Ide.Views.Workspace;

namespace Zero.Ide.Tests.Dialogs;

[TestClass]
public class ProjectPropertiesTests
{
  public TestContext TestContext { get; set; }

  /// <summary>Checks that the configuration view and toolbar edit a single draft.</summary>
  /// <returns>A task that completes after testing both selectors and the bound commands.</returns>
  [TestMethod]
  public async Task ConfigurationViewSharesSelectionAndProtectsBuiltInNamesAsync() =>
    await HeadlessTest.RunAsync(async () =>
    {
      using var folder = new TemporaryDirectory();
      var path = Path.Combine(folder.Path, "Example.zproj");
      File.WriteAllText(path, "<Project><Entry Path=\"main.zasm\"/></Project>");

      using var shell = CreateShell(folder);
      await shell.OpenWorkspaceFileAsync(path);
      await ExecuteAsync(shell, shell.SolutionExplorer.CmdProjectProperties!);

      var tab = shell.ActiveProperties!;
      tab.Selected = tab.Categories.Single(c => c.Title == "Build").Children.Single(c => c.Title == "Configurations");

      Assert.IsInstanceOfType<BuildConfigurationsView>(tab.CurrentView);

      var window = new Window { Content = new DockViewLocator().Build(tab), Width = 840, Height = 580 };

      try
      {
        window.Show();
        Dispatcher.UIThread.RunJobs();
        var controls = tab.CurrentView.GetVisualDescendants().ToList();
        var list = controls.OfType<ListBox>().Single();
        var name = controls.OfType<TextBox>().Single();
        var add = controls.OfType<Button>().Single(b => Equals(b.Content, "Add configuration"));
        var remove = controls.OfType<Button>().Single(b => Equals(b.Content, "Remove selected"));
        var selector = window.GetVisualDescendants().OfType<ComboBox>().Single();
        Assert.IsFalse(remove.IsEffectivelyEnabled);

        selector.SelectedItem = "Release";
        Assert.AreEqual("Release", list.SelectedItem);
        Assert.IsFalse(remove.IsEffectivelyEnabled);

        name.Text = "release";
        add.Command!.Execute(null);
        Assert.IsFalse(tab.IsModified);
        Assert.IsFalse(string.IsNullOrEmpty(tab.Error));
        Assert.AreEqual("release", name.Text);

        name.Text = " Profile ";
        add.Command.Execute(null);
        Dispatcher.UIThread.RunJobs();

        Assert.AreEqual("Profile", selector.SelectedItem);
        Assert.AreEqual("Profile", list.SelectedItem);
        Assert.AreEqual("", name.Text);
        Assert.IsTrue(remove.IsEffectivelyEnabled);
        Assert.IsTrue(tab.IsModified);

        list.SelectedItem = "Debug";
        Assert.AreEqual("Debug", selector.SelectedItem);
        Assert.IsFalse(remove.IsEffectivelyEnabled);

        list.SelectedItem = "Profile";
        remove.Command!.Execute(null);
        Assert.AreEqual("Debug", selector.SelectedItem);
        Assert.DoesNotContain("Profile", tab.Configurations);
      }
      finally
      {
        window.Close();
      }
    });

  [TestMethod]
  public async Task DebugKeepsNamedConfigurationAndRequestsSymbolsForThisBuildOnlyAsync()
  {
    using var folder = new TemporaryDirectory();
    var source = Path.Combine(folder.Path, "main.zasm");
    File.WriteAllText(source, "ret");

    var project = new ProjectBuildOptions([], null) { DebugSymbols = false };
    var compiler = new Mock<ICompilerService>();

    compiler.Setup(c => c.BuildAsync("compiler", source, "Profile", false,
      It.Is<ProjectBuildOptions>(o => o.DebugSymbols == true)))
      .ReturnsAsync(new CompilerResult(0, "built", "app.exe"));

    var request = new EditorExecutionRequest("compiler", "Profile", false, BuildExecutionMode.Debug,
      () => Task.FromResult<string?>(source), (_, _) => Task.CompletedTask, project);

    var result = await new EditorExecutionCoordinator(compiler.Object).ExecuteAsync(request, _ => { });
    Assert.AreEqual(BuildExecutionStateId.Completed, result.Stage, result.Error?.ToString());
    Assert.IsFalse(project.DebugSymbols);
  }

  [TestMethod]
  public async Task DockedPropertiesValidateAllPagesBeforeSavingAndReopenAsync() =>
    await HeadlessTest.RunAsync(async () =>
    {
      using var folder = new TemporaryDirectory();
      var path = Path.Combine(folder.Path, "Example.zproj");

      const string xml =
        "<Project Version=\"1\">" +
        "<Entry Path=\"main.zasm\"/>" +
        "<!--retain--><Custom Data=\"x\"/>" +
        "</Project>";

      File.WriteAllText(path, xml);

      using var shell = CreateShell(folder);
      await shell.OpenWorkspaceFileAsync(path);
      await ExecuteAsync(shell, shell.SolutionExplorer.CmdProjectProperties!);
      var tab = shell.ActiveProperties!;

      Assert.IsNotNull(tab, shell.Status);
      Assert.IsTrue(tab.CanFloat);
      Assert.IsTrue(shell.CmdSave.CanExecute());
      Assert.IsFalse(shell.CmdSaveAs.CanExecute());

      await ExecuteAsync(shell, shell.SolutionExplorer.CmdProjectProperties!);
      Assert.AreSame(tab, shell.ActiveProperties);

      var view = new DockViewLocator().Build(tab);
      Assert.IsInstanceOfType<ProjectPropertiesView>(view);
      var window = new Window { Content = view, Width = 840, Height = 580 };

      try
      {
        window.Show();
        Dispatcher.UIThread.RunJobs();
        Assert.IsNotEmpty(view.GetVisualDescendants().OfType<TreeView>());

        var startup = view.GetVisualDescendants().OfType<TextBox>().Single(t => t.Text == "main.zasm");
        startup.Text = "new.zasm";
        Dispatcher.UIThread.RunJobs();
        Assert.IsTrue(tab.IsModified);

        var compiler = Page(tab, "Build", "Compiler");
        compiler.Fields["Point"].Value = "invalid name";
        await ExecuteAsync(shell, shell.CmdSave);

        Assert.AreEqual(xml, File.ReadAllText(path));
        Assert.IsTrue(tab.IsModified);
        Assert.AreEqual("Compiler", tab.Heading);
        Assert.Contains("label", tab.Error);

        compiler.Fields["Point"].Value = "begin";
        compiler.Fields["Includes"].Value = "inc\nshared";
        Page(tab, "Application", "Package").Fields["Title"].Value = "Demo";
        Page(tab, "Source Code", "Standard Header").Fields["Header"].Value = "; {FileName}";
        await ExecuteAsync(shell, shell.CmdSave);

        Assert.IsFalse(tab.IsModified, shell.Status);

        var root = XElement.Load(path);
        Assert.IsNull(root.Element("Formatting"));
        Assert.AreEqual("new.zasm", (string?)root.Element("Entry")?.Attribute("Path"));
        Assert.AreEqual("begin", (string?)root.Element("Entry")?.Attribute("Point"));
        Assert.AreEqual("Demo", (string?)root.Element("Package")?.Attribute("Title"));
        Assert.AreEqual("x", (string?)root.Element("Custom")?.Attribute("Data"));
        Assert.Contains("<!--retain-->", File.ReadAllText(path));
        Assert.HasCount(2, root.Elements("IncludeDirectory"));
        Assert.Contains(Path.Combine(folder.Path, "main.zasm"), shell.Workspaces.Load(path).StartupProject!.Files);

        await ExecuteAsync(shell, shell.CmdCloseDocument);
        Assert.IsNull(shell.ActiveProperties);

        await ExecuteAsync(shell, shell.SolutionExplorer.CmdProjectProperties!);
        Assert.AreEqual("begin", Page(shell.ActiveProperties!, "Build", "Compiler").Fields["Point"].Value);

        var created = shell.Workspaces.AddProjectFile(path, "feature.zasm", "ret");
        Assert.AreEqual("; feature.zasm" + Environment.NewLine + "ret", File.ReadAllText(created));

        var reopened = shell.ActiveProperties!;
        Page(reopened, "Source Code", "Code Formatting").Fields["IndentWidth"].Value = "4";
        await ExecuteAsync(shell, shell.CmdSave);
        var updated = shell.Workspaces.Load(path).StartupProject!;
        Assert.Contains(created, updated.Files);
        Assert.AreEqual(4, updated.Formatting?.IndentWidth);

        File.WriteAllText(path, xml);
        Page(reopened, "Application", "Package").Fields["Title"].Value = "Conflict";
        await ExecuteAsync(shell, shell.CmdSave);

        Assert.Contains("changed on disk", reopened.Error);
        Assert.IsTrue(reopened.IsModified);
        Assert.AreEqual(xml, File.ReadAllText(path));
      }
      finally
      {
        window.Close();
      }
    });

  /// <summary>Verifies that double-clicking a project opens highlighted XML and preserves the solution and tree expansion.</summary>
  /// <param name="name">The project file name, including its project type extension.</param>
  /// <param name="startup">The XML element declaring the project's startup source.</param>
  /// <returns>A task that completes when the headless editor checks finish.</returns>
  [TestMethod]
  [DataRow("App.zproj", "<Entry Path=\"main.zasm\"/>")]
  [DataRow("Setup.nsisproj", "<Startup>setup.nsi</Startup>")]
  public async Task ExplorerOpensProjectAsXmlWithoutReplacingSolutionAsync(string name, string startup) =>
    await HeadlessTest.RunAsync(async () =>
    {
      using var folder = new TemporaryDirectory();
      var solution = Path.Combine(folder.Path, "Demo.zero");
      var path = Path.Combine(folder.Path, name);

      File.WriteAllText(solution, $"<Solution><Project Path=\"{name}\"/></Solution>");
      File.WriteAllText(path, $"<Project>{startup}</Project>");

      var dialogs = new Mock<IEditorDialogService>();
      dialogs.Setup(d => d.GetLocalFileAsync(path)).ReturnsAsync(LocalTestFile.Create(path).Object);
      using var shell = CreateShell(folder, dialogs: dialogs.Object);
      await shell.OpenWorkspaceFileAsync(solution);

      var explorer = shell.SolutionExplorer;
      var project = explorer.Roots.Single().Children.Single();
      project.IsExpanded = true;
      Assert.IsTrue(explorer.CmdOpenItem.CanExecute(project));

      var window = new Window { Content = new SolutionExplorerView { DataContext = explorer }, Width = 400, Height = 400 };
      try
      {
        window.Show();
        Dispatcher.UIThread.RunJobs();

        var label = window.GetVisualDescendants().OfType<TextBlock>().Single(t => t.Name == "FileNameText" && t.DataContext == project);
        window.UpdateLayout();
        var row = label.FindAncestorOfType<TreeViewItem>()!;

        Assert.IsTrue(row.IsExpanded);

        var point = label.TranslatePoint(new Point(label.Bounds.Width / 2, label.Bounds.Height / 2), window)!.Value;
        for (var i = 0; i < 2; i++)
        {
          window.MouseDown(point, MouseButton.Left);
          window.MouseUp(point, MouseButton.Left);
        }

        for (var i = 0; i < 100 && shell.IsBusy; i++)
          await Task.Delay(10, TestContext.CancellationToken);

        Assert.IsTrue(row.IsExpanded);
      }
      finally
      {
        window.Close();
      }

      Assert.AreEqual(solution, explorer.SolutionPath);
      Assert.AreEqual(File.ReadAllText(path), shell.Editor.Text);
      Assert.IsInstanceOfType<Highlighting.XmlHighlighting>(AddinHost.Default.GetEditorSyntaxBundleForFile(shell.Editor.FileName));

      var editor = shell.Editor;
      await explorer.CmdOpenItem.Execute(project, null);
      Assert.AreSame(editor, shell.Editor);
    });

  [TestMethod]
  public void InvalidConfigurationNamesAreRejected()
  {
    using var folder = new TemporaryDirectory();
    var path = Path.Combine(folder.Path, "app.zproj");

    foreach (var name in new[] { "../bad", "CON", "debug", "one/two", "Test" })
    {
      File.WriteAllText(
        path,
        $"<Project><Entry Path=\"main.zasm\"/><Configuration Name=\"test\"/><Configuration Name=\"{name}\"/></Project>");

      Assert.ThrowsExactly<InvalidDataException>(() => AddinHost.Default.Workspaces.Load(path));
    }
  }

  [TestMethod]
  public async Task NamedConfigurationReachesBuildRebuildRunAndCleanAsync() =>
    await HeadlessTest.RunAsync(async () =>
    {
      using var folder = new TemporaryDirectory();
      var path = Path.Combine(folder.Path, "App.zproj");
      File.WriteAllText(path, "<Project><Entry Path=\"main.zasm\"/></Project>");

      var compiler = new Mock<ICompilerService>();
      compiler.Setup(c => c.BuildAsync("compiler", It.IsAny<string>(), "Profile", It.IsAny<bool>(), It.IsAny<ProjectBuildOptions>()))
        .ReturnsAsync(new CompilerResult(0, "built", "app.exe"));

      var runner = new Mock<IProgramRunner>();
      using var shell = CreateShell(folder, compiler.Object, runner.Object);

      await shell.OpenWorkspaceFileAsync(path);
      await ExecuteAsync(shell, shell.SolutionExplorer.CmdProjectProperties!);

      var tab = shell.ActiveProperties!;
      tab.ConfigurationEditor.NewName = "Profile";
      tab.ConfigurationEditor.AddConfiguration.Execute();

      Page(tab, "Debug", "Symbols").Fields["DebugSymbols"].Checked = true;
      Page(tab, "Build", "General").Fields["Arguments"].Value = "--trace";
      Page(tab, "Build", "General").Fields["Environment"].Value = "MODE=profile";
      var output = Page(tab, "Build", "Output");
      Assert.AreSequenceEqual(["OutputName"], output.Fields.Keys.ToArray());
      output.Fields["OutputName"].Value = "Profiler";

      tab.Configuration = "Release";
      Assert.IsFalse(Page(tab, "Debug", "Symbols").Fields["DebugSymbols"].Checked);

      await ExecuteAsync(shell, shell.CmdSaveAll);
      Assert.Contains("Profile", shell.BuildConfigurations);

      shell.BuildConfiguration = "Profile";
      foreach (var command in new[] { shell.CmdBuild, shell.CmdRebuild, shell.CmdStart, shell.CmdClean })
        await ExecuteAsync(shell, command);

      compiler.Verify(c => c.BuildAsync("compiler", It.IsAny<string>(), "Profile", false,
        It.Is<ProjectBuildOptions>(o => o.DebugSymbols == true && o.Properties["OutputName"] == "Profiler")), Times.Exactly(2));

      compiler.Verify(c => c.BuildAsync("compiler", It.IsAny<string>(), "Profile", true, It.IsAny<ProjectBuildOptions>()), Times.Once);
      compiler.Verify(c => c.Clean(It.IsAny<string>(), "Profile", It.Is<ProjectBuildOptions>(o => o.Properties["OutputName"] == "Profiler")), Times.Once);
      runner.Verify(r => r.RunConfigured("app.exe", folder.Path, false,
        It.Is<ProjectBuildOptions>(o => o.Arguments == "--trace" && o.EnvironmentVariables["MODE"] == "profile")), Times.Once);

      tab.Configuration = "Profile";
      tab.ConfigurationEditor.RemoveConfiguration.Execute();
      await ExecuteAsync(shell, shell.CmdSave);

      Assert.AreEqual("Debug", shell.BuildConfiguration);
      Assert.DoesNotContain("Profile", shell.BuildConfigurations);
    });

  [TestMethod]
  public async Task NsisDraftIsScopedToSelectedProjectAndCanCancelCloseAsync() =>
    await HeadlessTest.RunAsync(async () =>
    {
      const string original = "<Project><Entry Path=\"app.zasm\"/></Project>";

      using var folder = new TemporaryDirectory();
      var path = Path.Combine(folder.Path, "Setup.nsisproj");
      var solution = Path.Combine(folder.Path, "App.zero");
      var app = Path.Combine(folder.Path, "App.zproj");

      File.WriteAllText(app, original);
      File.WriteAllText(path, "<Project><Startup>old.nsi</Startup></Project>");
      File.WriteAllText(solution, "<Solution><Project Path=\"App.zproj\"/><Project Path=\"Setup.nsisproj\"/></Solution>");

      var dialogs = new Mock<IEditorDialogService>();
      dialogs.SetupSequence(d => d.ConfirmSaveAsync(It.IsAny<string>())).ReturnsAsync(SaveChangesChoice.Cancel).ReturnsAsync(SaveChangesChoice.Save);

      using var shell = CreateShell(folder, dialogs: dialogs.Object);
      await shell.OpenWorkspaceFileAsync(solution);

      var explorer = shell.SolutionExplorer;
      explorer.SelectedNode = explorer.Roots.Single().Children.Last();

      await ExecuteAsync(shell, explorer.CmdProjectProperties!);
      var tab = shell.ActiveProperties!;

      Assert.DoesNotContain(n => n.Title == "Debug", tab.Categories);

      Page(tab, "Application", "General").Fields["Path"].Value = "new.nsi";
      Page(tab, "Build", "Compiler").Fields["Defines"].Value = "DEBUG\nPRODUCT=Demo";
      tab.Configuration = "Release";
      Page(tab, "Build", "Compiler").Fields["WarningsAsErrors"].Checked = true;
      await ExecuteAsync(shell, shell.CmdCloseDocument);

      Assert.AreSame(tab, shell.ActiveProperties);
      Assert.Contains("old.nsi", File.ReadAllText(path));

      await ExecuteAsync(shell, shell.CmdCloseSolution);
      Assert.IsNull(shell.ActiveProperties);
      Assert.IsEmpty(explorer.Roots);

      var project = shell.Workspaces.Load(path).StartupProject!;
      Assert.AreEqual("new.nsi", Path.GetFileName(project.EntryPath));
      Assert.AreEqual("DEBUG\nPRODUCT=Demo", project.Configurations["Debug"].Properties["Defines"]);
      Assert.AreEqual("true", project.Configurations["Release"].Properties["WarningsAsErrors"]);
      Assert.AreEqual(original, File.ReadAllText(app));
    });

  /// <summary>Checks folder discovery, lazy expansion, refresh and non-destructive removal.</summary>
  /// <param name="name">Project filename selecting the binding.</param>
  /// <param name="entry">Binding-specific startup declaration.</param>
  /// <param name="source">Name of a source created after opening the project.</param>
  /// <returns>A task that completes after reopening the edited manifest.</returns>
  [TestMethod]
  [DataRow("App.zproj", "<Entry Path='main.zasm'/><IncludeDirectory Path='src'/>", "late.zasm")]
  [DataRow("App.nsisproj", "<Startup>main.nsi</Startup>", "late.nsi")]
  public async Task ProjectDiscoversFilesAndAppliesRemovalsAsync(string name, string entry, string source) =>
    await HeadlessTest.RunAsync(async () =>
    {
      using var folder = new TemporaryDirectory();
      var path = Path.Combine(folder.Path, name);

      var xml = $"""
        <Project>
          {entry}
          <File Path="src/legacy.txt" />
          <ItemGroup>
            <Compile Remove="**\*.tmp" />
            <None Remove="cache/**;./skip.txt" />
            <Content Remove="src\private\**\*" />
            <Folder Remove="archive" />
          </ItemGroup>
        </Project>
        """;

      File.WriteAllText(path, xml);
      foreach (var directory in new[] { "src/private", "archive", "cache", "empty", "bin" })
        Directory.CreateDirectory(Path.Combine(folder.Path, directory));

      foreach (var file in new[]
      {
        "src/legacy.txt",
        "src/logo.png",
        "src/a.tmp",
        "src/private/a.txt",
        "cache/b.txt",
        "archive/c.txt",
        "top.tmp",
        "skip.txt",
        ".hidden",
      })
      {
        File.WriteAllText(Path.Combine(folder.Path, file), "data");
      }

      using var shell = CreateShell(folder);
      await shell.OpenWorkspaceFileAsync(path);
      var explorer = shell.SolutionExplorer;
      var root = explorer.Roots.Single();

      Assert.Contains(n => n.Name == "empty", root.Children);
      Assert.Contains(n => n.Name == "bin", root.Children);
      Assert.Contains(n => n.Name == ".hidden", root.Children);
      Assert.DoesNotContain(n => n.Name is "cache" or "archive" or "skip.txt" or "top.tmp", root.Children);

      var src = root.Children.Single(n => n.Name == "src");
      await src.LoadChildrenAsync();
      Assert.HasCount(2, src.Children);
      Assert.AreSame(root, src.Children.Single(n => n.Name == "logo.png").ProjectOwner);
      Assert.AreSame(root, src.Children.Single(n => n.Name == "legacy.txt").ProjectOwner);

      var late = Path.Combine(folder.Path, source);
      File.WriteAllText(late, "new");
      await explorer.CmdRefresh.Execute(null);
      root = explorer.Roots.Single();

      Assert.Contains(n => n.Path == late, root.Children);
      Assert.AreEqual(xml, File.ReadAllText(path));

      explorer.SelectedNode = root.Children.Single(n => n.Name == "src");
      Assert.IsTrue(explorer.CanRemoveItem);

      await ExecuteAsync(shell, explorer.CmdRemoveFromProject!);
      Assert.DoesNotContain(n => n.Name == "src", root.Children);
      Assert.IsTrue(File.Exists(Path.Combine(folder.Path, "src/logo.png")));
      Assert.Contains("src/**", File.ReadAllText(path));

      var reopened = shell.Workspaces.Load(path);
      Assert.DoesNotContain(n => n.Name == "src", reopened.Root.Children);
      Assert.DoesNotContain(f => f.EndsWith(".tmp") || f.EndsWith(".txt") || f.EndsWith(".png"), reopened.StartupProject!.Files);
      Assert.Contains(late, reopened.StartupProject.Files);
    });

  /// <summary>Verifies competing drafts and invalid XML leave the saved project intact.</summary>
  /// <param name="name">The project filename.</param>
  /// <param name="entry">The project-specific startup declaration.</param>
  /// <returns>A task that completes after checking both save directions and Save All.</returns>
  [TestMethod]
  [DataRow("Demo.zproj", "<Entry Path=\"main.zasm\"/>")]
  [DataRow("Setup.nsisproj", "<Startup>setup.nsi</Startup>")]
  public async Task ProjectTabsProtectUnsavedDraftsAsync(string name, string entry) =>
    await HeadlessTest.RunAsync(async () =>
    {
      using var folder = new TemporaryDirectory();
      var path = Path.Combine(folder.Path, name);
      var original = $"<Project>{entry}</Project>";

      File.WriteAllText(path, original);
      var dialogs = new Mock<IEditorDialogService>();
      dialogs.Setup(d => d.GetLocalFileAsync(path)).ReturnsAsync(LocalTestFile.Create(path).Object);

      using var shell = CreateShell(folder, dialogs: dialogs.Object);
      await shell.OpenWorkspaceFileAsync(path);

      var explorer = shell.SolutionExplorer;
      await ExecuteAsync(shell, explorer.CmdProjectProperties!);

      var tab = shell.ActiveProperties!;
      await explorer.CmdOpenItem.Execute(explorer.Roots.Single(), null);

      var xml = shell.ActiveDocument!;
      xml.Editor.Text = "<Project>";
      await ExecuteAsync(shell, shell.CmdSave);

      Assert.AreEqual(original, File.ReadAllText(path));
      Assert.IsTrue(xml.Editor.IsModified);
      Assert.IsFalse(tab.IsModified);

      var draft = $"<Project>{entry}<Package Title=\"XML draft\"/></Project>";
      xml.Editor.Text = draft;
      Page(tab, "Application", "Package").Fields["Title"].Value = "Page draft";
      await ExecuteAsync(shell, shell.CmdSave);
      Assert.Contains("unsaved changes", shell.Status);

      shell.DockFactory.ShowProperties(tab);
      await ExecuteAsync(shell, shell.CmdSave);
      Assert.Contains("unsaved changes", shell.Status);

      await ExecuteAsync(shell, shell.CmdSaveAll);
      Assert.AreEqual(original, File.ReadAllText(path));
      Assert.AreEqual(draft, xml.Editor.Text);
      Assert.AreEqual("Page draft", Page(tab, "Application", "Package").Fields["Title"].Value);
      Assert.IsTrue(xml.Editor.IsModified);
      Assert.IsTrue(tab.IsModified);
    });

  /// <summary>Checks repeated saves in both directions, including the saved file hash and build configuration list.</summary>
  /// <param name="name">The project filename.</param>
  /// <param name="entry">The project-specific startup declaration.</param>
  /// <returns>A task that completes after the two open tabs have been checked.</returns>
  [TestMethod]
  [DataRow("Demo.zproj", "<Entry Path=\"main.zasm\"/>")]
  [DataRow("Setup.nsisproj", "<Startup>setup.nsi</Startup>")]
  public async Task ProjectTabsRefreshEachOtherOnSaveAsync(string name, string entry) =>
    await HeadlessTest.RunAsync(async () =>
    {
      using var folder = new TemporaryDirectory();
      var path = Path.Combine(folder.Path, name);
      var solution = Path.Combine(folder.Path, "Both.zero");

      File.WriteAllText(solution, $"<Solution><Project Path=\"{name}\"/></Solution>");
      File.WriteAllText(path, $"<Project>{entry}</Project>");

      var dialogs = new Mock<IEditorDialogService>();
      dialogs.Setup(d => d.GetLocalFileAsync(path)).ReturnsAsync(LocalTestFile.Create(path).Object);
      using var shell = CreateShell(folder, dialogs: dialogs.Object);
      await shell.OpenWorkspaceFileAsync(solution);

      var explorer = shell.SolutionExplorer;
      var node = explorer.Roots.Single().Children.Single();
      explorer.SelectedNode = node;

      Assert.IsTrue(explorer.CmdRevealItem.CanExecute(node));

      await explorer.CmdRevealItem.Execute(node, null);

      dialogs.Verify(d => d.ShowInFileExplorerAsync(path), Times.Once);
      await explorer.CmdOpenItem.Execute(node, null);

      var xml = shell.ActiveDocument!;
      await ExecuteAsync(shell, explorer.CmdProjectProperties!);

      var tab = shell.ActiveProperties!;
      tab.Configuration = "Release";
      tab.Selected = tab.Categories.Single(c => c.Title == "Application").Children.Single(c => c.Title == "Package");
      Page(tab, "Application", "Package").Fields["Title"].Value = "From properties";
      await ExecuteAsync(shell, shell.CmdSave);

      Assert.AreEqual(File.ReadAllText(path), xml.Editor.Text);
      Assert.Contains("From properties", xml.Editor.Text);
      Assert.IsFalse(xml.Editor.IsModified);

      tab.ConfigurationEditor.NewName = "Pending";
      shell.DockFactory.Activate(xml);
      xml.Editor.Text = $"<Project>{entry}<Package Title=\"From XML\"/><Configuration Name=\"Profile\"/><!--keep--></Project>";
      await ExecuteAsync(shell, shell.CmdSave);

      Assert.AreEqual(xml.Editor.Text, File.ReadAllText(path));
      Assert.IsFalse(xml.Editor.IsModified);
      Assert.AreSame(xml, shell.ActiveDocument);
      Assert.AreEqual(solution, explorer.SolutionPath);
      Assert.Contains("Profile", shell.BuildConfigurations);
      Assert.Contains("Profile", tab.Configurations);
      Assert.AreEqual("Pending", tab.ConfigurationEditor.NewName);
      Assert.AreEqual("Release", tab.Configuration);
      Assert.AreEqual("Package", tab.Heading);
      Assert.AreEqual("From XML", Page(tab, "Application", "Package").Fields["Title"].Value);
      Assert.IsFalse(tab.IsModified);

      Page(tab, "Application", "Package").Fields["Title"].Value = "After reload";
      await ExecuteAsync(shell, shell.CmdSaveAll);

      Assert.Contains("After reload", xml.Editor.Text);
      Assert.Contains("<!--keep-->", xml.Editor.Text);
      Assert.AreEqual(File.ReadAllText(path), xml.Editor.Text);
      Assert.IsFalse(tab.IsModified);
      Assert.IsFalse(xml.Editor.IsModified);
    });

  [TestMethod]
  [DataRow(".zasm")]
  [DataRow(".nsi")]
  public void RegisteredFormattersPreserveOperandsAndFinalNewline(string extension)
  {
    var formatter = AddinHost.Default.GetCodeFormatter(extension);
    Assert.IsNotNull(formatter);

    var style = new CodeFormattingOptions(100, 4, 2, "LF", true, true);
    Assert.AreEqual("    a\tb\nend", formatter.Format("\ta\tb  \r\nend ", style));
  }

  /// <summary>Checks launch fields for a third-party binding independent of its project suffix.</summary>
  /// <param name="installer">Whether the binding launches an installer.</param>
  /// <returns>A task that completes after validating the launch fields.</returns>
  [TestMethod]
  [DataRow(true)]
  [DataRow(false)]
  public async Task RunSettingsFollowBindingCapabilitiesAsync(bool installer) =>
    await HeadlessTest.RunAsync(() =>
    {
      using var folder = new TemporaryDirectory();
      var path = Path.Combine(folder.Path, "Example.customproj");
      File.WriteAllText(path, "<Project><Main>entry.custom</Main></Project>");

      var binding = new Mock<IProjectBinding>();
      binding.SetupGet(b => b.ProjectExtension).Returns(".customproj");
      binding.SetupGet(b => b.EntryElement).Returns("Main");
      binding.SetupGet(b => b.CompilerId).Returns("Example.Compiler");
      binding.SetupGet(b => b.FileTypes).Returns([new ProjectFileType(".custom", true)]);
      binding.SetupGet(b => b.RunsInstaller).Returns(installer);
      binding.Setup(b => b.ReadEntry(It.IsAny<XElement>())).Returns(new ProjectEntry("entry.custom"));

      var loader = new ProjectWorkspaceLoader(new ProjectBindings([binding.Object]));
      var tab = new ProjectPropertiesDocument(loader, path, "Debug");
      var page = Page(tab, "Build", "General");

      Assert.AreEqual(!installer, page.Fields.ContainsKey("Environment"));

      if (!installer)
      {
        page.Fields["Environment"].Value = "missing separator";
        Assert.IsFalse(page.ValidateChanges());

        page.Fields["Environment"].Value = "MODE=test";
      }

      Assert.IsTrue(page.ValidateChanges());

      page.Fields["Arguments"].Value = "--test";
      Assert.AreEqual("--test", tab.Save()!.Configurations["Debug"].Arguments);

      return Task.CompletedTask;
    });

  /// <summary>Checks the shared properties tree and configuration scope for both language bindings.</summary>
  /// <param name="name">The project file name that selects the binding.</param>
  /// <param name="entry">The binding-specific startup element.</param>
  /// <returns>A task that completes after the registered pages have been checked.</returns>
  [TestMethod]
  [DataRow("Demo.zproj", "<Entry Path=\"main.zasm\"/>")]
  [DataRow("Setup.nsisproj", "<Startup>setup.nsi</Startup>")]
  public async Task SharedPagesKeepTheirCategoriesAndConfigurationScopeAsync(string name, string entry) =>
    await HeadlessTest.RunAsync(async () =>
    {
      using var folder = new TemporaryDirectory();
      var path = Path.Combine(folder.Path, name);
      File.WriteAllText(path, $"<Project>{entry}</Project>");

      using var shell = CreateShell(folder);
      await shell.OpenWorkspaceFileAsync(path);
      await ExecuteAsync(shell, shell.SolutionExplorer.CmdProjectProperties!);
      var tab = shell.ActiveProperties;

      Assert.IsNotNull(tab, shell.Status);

      foreach (var (category, title, scoped) in new[]
      {
        ("Application", "Package", false),
        ("Packages", "Dependencies", false),
        ("Source Code", "Code Formatting", false),
        ("Source Code", "Standard Header", false),
        ("Build", "Configurations", false),
        ("Build", "General", true),
      })
      {
        var node = tab.Categories.Single(c => c.Title == category).Children.Single(c => c.Title == title);
        Assert.AreEqual(scoped, node.Page!.IsConfigurationSpecific, $"{category} / {title}");

        tab.Selected = node;
        Assert.IsNotNull(tab.CurrentView, $"{category} / {title}");
      }

      Assert.IsFalse(tab.IsModified);
    });

  private static MainWindowViewModel CreateShell(TemporaryDirectory folder, ICompilerService? compiler = null,
    IProgramRunner? runner = null, IEditorDialogService? dialogs = null)
  {
    var settings = Mock.Of<ISettingsService>(s => s.Ide == IdeSettings.Default);
    Mock.Get(settings)
        .Setup(s => s.ReadAddinOptions("Compiler"))
        .Returns(new Dictionary<string, string> { ["Path"] = "compiler" });

    return new MainWindowViewModel(
      new EditorViewModel(),
      dialogs ?? Mock.Of<IEditorDialogService>(),
      settings,
      compiler,
      runner,
      recentWorkspaces: new RecentWorkspaceService(Path.Combine(folder.Path, "recent.json")));
  }

  private static async Task ExecuteAsync(MainWindowViewModel shell, DelegateCommand command)
  {
    Assert.IsTrue(command.CanExecute(), shell.Status);

    var done = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
    PropertyChangedEventHandler handler = (_, e) =>
    {
      if (e.PropertyName == nameof(shell.IsBusy) && !shell.IsBusy)
        done.TrySetResult();
    };

    shell.PropertyChanged += handler;

    try
    {
      command.Execute();
      await done.Task.WaitAsync(TimeSpan.FromSeconds(5));
    }
    finally
    {
      shell.PropertyChanged -= handler;
    }
  }

  private static ProjectFormPage Page(ProjectPropertiesDocument tab, string category, string title) =>
    (ProjectFormPage)tab.Categories.Single(c => c.Title == category).Children.Single(c => c.Title == title).Page!;
}
