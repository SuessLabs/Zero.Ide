// Copyright Xeno Innovations, Inc. 2026
// See the LICENSE file in the project root for more information.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Xml.Linq;
using Avalonia.Platform.Storage;
using AvaloniaEdit.Document;
using AvaloniaEdit.Highlighting;
using Moq;
using Prism.Commands;
using Zero.Ide.Addins;
using Zero.Ide.Extensibility.Build;
using Zero.Ide.Highlighting;
using Zero.Ide.Models;
using Zero.Ide.Services;
using Zero.Ide.Services.Build;
using Zero.Ide.Services.Dialogs;
using Zero.Ide.Services.Execution;
using Zero.Ide.ViewModels;
using Zero.Ide.ViewModels.Editor;

namespace Zero.Ide.Tests.AddinIntegration;

[TestClass]
public class NsisBuildTests
{
  [TestMethod]
  public async Task AddExistingFilesLinksSelectedSourcesAndPreservesStartupAsync() =>
    await HeadlessTest.RunAsync(async () =>
    {
      var folder = Directory.CreateTempSubdirectory();
      try
      {
        var directory = folder.CreateSubdirectory("Installer").FullName;
        var project = Path.Combine(directory, "Demo.nsisproj");
        File.WriteAllText(project, """<Project><Startup>Setup.nsi</Startup></Project>""");

        var entry = Path.Combine(directory, "Setup.nsi");
        var script = Path.Combine(directory, "Tools.NSI");
        var header = Path.Combine(folder.FullName, "Shared Header.nsh");
        var assembler = Path.Combine(directory, "Extra.nsl");

        foreach (var path in new[] { entry, script, header, assembler })
          File.WriteAllText(path, "original");

        var dialogs = CreateDialogs(null);

        dialogs.Setup(d => d.SelectProjectFilesAsync(directory, It.Is<IReadOnlyList<string>>(
          types => types.SequenceEqual(new[] { ".nsi", ".nsh", ".nsl" }))))
          .ReturnsAsync([entry, script, header, assembler, script]);

        using var shell = new MainWindowViewModel(CreateEditor(), dialogs.Object);
        await shell.OpenWorkspaceFileAsync(project);
        var explorer = shell.SolutionExplorer;
        var root = explorer.Roots.Single();
        explorer.SelectedNode = root;

        Assert.IsTrue(explorer.CanAddExistingFiles);

        await ExecuteAsync(shell, explorer.CmdAddExistingFiles!);
        await ExecuteAsync(shell, explorer.CmdAddExistingFiles!);

        Assert.HasCount(4, root.Children);
        Assert.AreEqual(entry, root.Children.Single(child => child.IsStartupFile).Path);

        var xml = XDocument.Load(project).Root!;
        Assert.AreEqual("Setup.nsi", xml.Element("Startup")!.Value);
        Assert.AreSequenceEqual(
          ["Tools.NSI", "../Shared Header.nsh", "Extra.nsl"],
          [.. xml.Elements("File").Select(file => (string)file.Attribute("Path")!)]);

        Assert.AreEqual("original", File.ReadAllText(header));
        Assert.IsFalse(File.Exists(Path.Combine(directory, "Shared Header.nsh")));

        explorer.SelectedNode = root.Children.Single(child => child.Path == script);

        Assert.IsFalse(explorer.CanAddExistingFiles);
        Assert.IsTrue(explorer.CanSetStartupFile);
        Assert.HasCount(4, AddinHost.Default.Workspaces.Load(project).Root.Children);
      }
      finally
      {
        folder.Delete(true);
      }
    });

  [TestMethod]
  [DataRow(true)]
  [DataRow(false)]
  public async Task DeleteChangesProjectDiskAndEditorOnlyAfterConfirmationAsync(bool confirm) =>
    await HeadlessTest.RunAsync(async () =>
    {
      var folder = Directory.CreateTempSubdirectory();
      try
      {
        const string original = """<Project><Startup>main.nsi</Startup><File Path="extra.nsh"/></Project>""";

        var project = Path.Combine(folder.FullName, "Example.nsisproj");
        var source = Path.Combine(folder.FullName, "extra.nsh");

        File.WriteAllText(project, original);
        File.WriteAllText(source, "original");

        var file = new Mock<IStorageFile>();
        file.SetupGet(f => f.Name).Returns("extra.nsh");
        file.SetupGet(f => f.Path).Returns(new Uri(source));
        file.Setup(f => f.OpenReadAsync()).ReturnsAsync(() => (Stream)File.OpenRead(source));

        var dialogs = CreateDialogs(null);
        dialogs.Setup(d => d.GetLocalFileAsync(source)).ReturnsAsync(file.Object);
        dialogs.Setup(d => d.ConfirmDeleteAsync(source, "Example.nsisproj", true)).ReturnsAsync(confirm);
        using var shell = new MainWindowViewModel(CreateEditor(), dialogs.Object);

        await shell.OpenWorkspaceFileAsync(project);
        await shell.OpenWorkspaceFileAsync(source);

        var document = shell.ActiveDocument!;
        document.Editor.Text = "unsaved";

        var explorer = shell.SolutionExplorer;
        var root = explorer.Roots.Single();
        explorer.SelectedNode = root.Children.Single(node => node.Path == source);
        await ExecuteAsync(shell, explorer.CmdDeleteFile!);

        dialogs.Verify(d => d.ConfirmDeleteAsync(source, "Example.nsisproj", true), Times.Once);
        Assert.AreEqual(!confirm, File.Exists(source));
        Assert.AreEqual(!confirm, shell.Documents.Contains(document));
        Assert.AreEqual(!confirm, root.Children.Any(node => node.Path == source));
        Assert.AreEqual(!confirm, AddinHost.Default.Workspaces.Load(project).StartupProject!.Files.Contains(source));
        if (!confirm)
        {
          Assert.AreEqual(original, File.ReadAllText(project));
          Assert.AreEqual("original", File.ReadAllText(source));
          Assert.AreEqual("unsaved", document.Editor.Text);
        }
      }
      finally
      {
        folder.Delete(true);
      }
    });

  [TestMethod]
  public void NsisProjectRequiresOneStartupScript()
  {
    var fixture = Directory.CreateTempSubdirectory();
    try
    {
      var project = Path.Combine(fixture.FullName, "Example.nsisproj");
      File.WriteAllText(project, """<Project><Startup Path="Example.nsi" /></Project>""");
      var workspace = AddinHost.Default.Workspaces.Load(project);

      Assert.AreEqual(Path.ChangeExtension(project, ".nsi"), workspace.StartupProject!.EntryPath);

      var solution = Path.Combine(fixture.FullName, "Example.zero");
      File.WriteAllText(solution, """<Solution><Project Path="Example.nsisproj"/></Solution>""");

      Assert.AreEqual(workspace.StartupProject.EntryPath, AddinHost.Default.Workspaces.Load(solution).StartupProject!.EntryPath);

      foreach (var xml in new[] { "", "<Startup>a.nsh</Startup>", "<Startup>a.nsi</Startup><Startup>b.nsi</Startup>" })
      {
        File.WriteAllText(project, $"<Project>{xml}</Project>");
        Assert.ThrowsExactly<InvalidDataException>(() => AddinHost.Default.Workspaces.Load(project));
      }
    }
    finally
    {
      fixture.Delete(true);
    }
  }

  [TestMethod]
  public async Task NsisStartupFileIsScopedToItsProjectAsync() =>
    await HeadlessTest.RunAsync(async () =>
    {
      var fixture = Directory.CreateTempSubdirectory();
      try
      {
        var solution = Path.Combine(fixture.FullName, "Demo.zero");
        var project = Path.Combine(fixture.FullName, "Installer.nsisproj");
        File.WriteAllText(solution, """
<Solution StartupProject="App.zproj">
  <Project Path="App.zproj" />
  <Project Path="Installer.nsisproj" />
</Solution>
""");

        File.WriteAllText(Path.Combine(fixture.FullName, "App.zproj"), """<Project><Entry Path="main.zasm" /></Project>""");
        File.WriteAllText(Path.Combine(fixture.FullName, "main.zasm"), "start: ret");
        File.WriteAllText(project, """
<Project>
  <Startup Path="setup.nsi" />
  <File Path="setup.nsi" />
  <File Path="tools/Other.NSI" />
</Project>
""");

        using var shell = new MainWindowViewModel(CreateEditor(), CreateDialogs(null).Object);
        await shell.OpenWorkspaceFileAsync(solution);

        var explorer = shell.SolutionExplorer;
        var projects = explorer.Roots.Single().Children;
        var script = projects[1].Children.Single(file => file.Name == "Other.NSI");

        explorer.SelectedNode = script;
        await explorer.CmdSetStartupFile.Execute(script, null);

        Assert.IsTrue(script.IsStartupFile);
        Assert.IsTrue(projects[0].IsStartupProject);
        Assert.AreEqual("start: ret", shell.Editor.ReadProjectEntryText?.Invoke());

        var root = XDocument.Load(project).Root!;
        Assert.AreEqual("tools/Other.NSI", (string?)root.Element("Startup")!.Attribute("Path"));
        Assert.HasCount(2, root.Elements("File").ToList());
      }
      finally
      {
        fixture.Delete(true);
      }
    });

  [TestMethod]
  [DoNotParallelize]
  public async Task NsisStartupRunsOnlyTheCompiledInstallerAsync() =>
    await HeadlessTest.RunAsync(async () =>
    {
      var fixture = Directory.CreateTempSubdirectory("Zero NSIS ");
      try
      {
        using var host = new AddinHost();
        host.Discover(fixture.FullName, AppContext.BaseDirectory, Path.Combine(fixture.FullName, "Packages"));
        foreach (var extension in new[] { ".nsi", ".nsh", ".nsl" })
        {
          var bundle = host.GetEditorSyntaxBundle(extension)!;
          var example = extension == ".nsl" ? "#include\nfunction test() { // comment" : "!include\nOutFile \"a;b.exe\" ; comment";
          foreach (var dark in new[] { true, false })
          {
            var definition = EditorHighlighting.GetDefinition(bundle, dark);
            Assert.IsNotNull(definition);

            using var highlighter = new DocumentHighlighter(new TextDocument(example), definition);
            Assert.AreEqual("Directive", highlighter.HighlightLine(1).Sections.First().Color.Name);
            Assert.AreEqual("Instruction", highlighter.HighlightLine(2).Sections.First().Color.Name);
            Assert.AreEqual("Comment", highlighter.HighlightLine(2).Sections.Last().Color.Name);
          }

          var provider = host.GetEditorIntelliSenseProvider(extension)!;
          var directive = extension == ".nsl" ? "#include" : "!include";

          Assert.Contains(i => i.Text == directive, provider.GetCompletions(new(directive[..4], 4, [], false))!.Items);
          Assert.Contains(i => i.Text == "$INSTDIR", provider.GetCompletions(new("File $IN", 8, [], false))!.Items);

          var comment = extension == ".nsl" ? "//File" : "; File";
          Assert.IsNull(provider.GetCompletions(new(comment, 6, [new(0, 6)], false)));
        }

        var field = host.GetOptionsPages().Single(p => p.Key == "NSIS").Fields.Single();
        Assert.IsTrue(field.BrowseFolder);
        Assert.AreEqual("https://nsis.sourceforge.io/Download", field.DownloadUri!.AbsoluteUri);

        var project = Path.Combine(fixture.FullName, "Example.nsisproj");
        var entry = Path.Combine(fixture.FullName, "main script.nsi");
        var output = Path.Combine(fixture.FullName, "Custom Setup.exe");

        File.WriteAllText(project, """
    <Project>
      <File Path="main script.nsi"/>
      <Startup>other.nsi</Startup>
      <File Path="common.nsh"/>
      <Configuration Name="Shipping" Defines="PRODUCT=Custom Setup" WarningsAsErrors="true"/>
    </Project>
    """);
        File.WriteAllText(Path.Combine(fixture.FullName, "other.nsi"), "!error Wrong script");
        File.WriteAllText(entry, "OutFile \"${PRODUCT}.exe\"\nRequestExecutionLevel user\nSection\nSectionEnd\n");

        var settings = Mock.Of<ISettingsService>(s => s.Ide == IdeSettings.Default);
        var path = Path.GetFullPath("../../../../tools/nsis/3.11/nsis-3.11", AppContext.BaseDirectory);

        Mock.Get(settings).Setup(s => s.ReadAddinOptions("NSIS")).Returns(new Dictionary<string, string> { ["Path"] = path });

        var runner = new Mock<IProgramRunner>(MockBehavior.Strict);
        runner.Setup(r => r.RunInstaller(output, fixture.FullName));
        var compiler = new Mock<ICompilerService>(MockBehavior.Strict);

        compiler.Setup(c => c.BuildAsync(path, entry, "Shipping", false,
          It.Is<ProjectBuildOptions>(o => o.Properties["Defines"] == "PRODUCT=Custom Setup")))
          .ReturnsAsync(new CompilerResult(0, "Compiled", output));

        var real = OperatingSystem.IsWindows() && File.Exists(Path.Combine(path, "makensis.exe"));

        using var shell = new MainWindowViewModel(CreateEditor(), CreateDialogs(null).Object, settings,
          compilerService: real ? new CompilerService(host) : compiler.Object, programRunner: runner.Object);

        await shell.OpenWorkspaceFileAsync(project);
        var explorer = shell.SolutionExplorer;
        var files = explorer.Roots.Single().Children;
        var original = files.Single(file => file.IsStartupFile);

        Assert.AreEqual("other.nsi", original.Name);
        explorer.SelectedNode = files.Single(file => file.Name == "common.nsh");

        Assert.IsFalse(explorer.CanSetStartupFile);
        var selected = files.Single(file => file.Path == entry);
        explorer.SelectedNode = selected;

        Assert.IsTrue(explorer.CanSetStartupFile);
        await explorer.CmdSetStartupFile.Execute(selected, null);

        Assert.IsFalse(original.IsStartupFile);
        Assert.IsTrue(selected.IsStartupFile);
        Assert.AreEqual("main script.nsi", XDocument.Load(project).Root!.Element("Startup")!.Value);

        var reopened = AddinHost.Default.Workspaces.Load(project);
        Assert.AreEqual(entry, reopened.Root.Children.Single(file => file.IsStartupFile).Path);
        Assert.Contains(original.Path, reopened.StartupProject!.Files);
        shell.BuildConfiguration = "Shipping";
        Assert.IsTrue(shell.CmdStart.CanExecute(), shell.Status);

        await ExecuteAsync(shell, shell.CmdStart);
        Assert.Contains("Custom Setup.exe", shell.BuildOutput, shell.BuildOutput);

        runner.Verify(r => r.RunInstaller(output, fixture.FullName), Times.Once);
        if (real)
        {
          Assert.IsTrue(File.Exists(output));
          File.WriteAllText(entry, "!error Build failed");
          await ExecuteAsync(shell, shell.CmdStart);
          runner.Verify(r => r.RunInstaller(It.IsAny<string>(), It.IsAny<string>()), Times.Once);
        }
      }
      finally
      {
        fixture.Delete(true);
      }
    });

  [TestMethod]
  public async Task RemovingSharedHeaderOnlyChangesItsSelectedProjectAsync() =>
    await HeadlessTest.RunAsync(async () =>
    {
      var folder = Directory.CreateTempSubdirectory();
      try
      {
        var solution = Path.Combine(folder.FullName, "Demo.zero");
        var first = Path.Combine(folder.FullName, "First.nsisproj");
        var second = Path.Combine(folder.FullName, "Second.nsisproj");
        var header = Path.Combine(folder.FullName, "common.nsh");
        File.WriteAllText(header, "!define VERSION 1");
        File.WriteAllText(solution, """
<Solution><Project Path="First.nsisproj"/><Project Path="Second.nsisproj"/></Solution>
""");
        const string manifest = """
<Project>
  <Startup Path="main.nsi"/>
  <File Path="common.nsh"/>
  <File Path="other.nsi"/>
</Project>
""";
        File.WriteAllText(first, manifest);
        File.WriteAllText(second, manifest);
        using var shell = new MainWindowViewModel(CreateEditor(), CreateDialogs(null).Object);
        await shell.OpenWorkspaceFileAsync(solution);
        var explorer = shell.SolutionExplorer;
        var projects = explorer.Roots.Single().Children;
        var owner = projects[1];
        explorer.SelectedNode = owner.Children.Single(node => node.Path == header);
        Assert.IsTrue(explorer.IsProjectFileSelected);
        await ExecuteAsync(shell, explorer.CmdRemoveFromProject!);

        Assert.AreEqual("!define VERSION 1", File.ReadAllText(header));
        Assert.AreEqual(manifest, File.ReadAllText(first));
        Assert.IsTrue(projects[0].IsStartupProject);
        Assert.AreSame(owner, explorer.SelectedNode);
        Assert.IsFalse(explorer.IsProjectFileSelected);
        Assert.HasCount(2, owner.Children);
        var reopened = AddinHost.Default.Workspaces.Load(second);
        Assert.AreEqual("main.nsi", reopened.Root.Children.Single(node => node.IsStartupFile).Name);
        Assert.AreEqual(Path.Combine(folder.FullName, "other.nsi"), reopened.StartupProject!.Files.Single());
      }
      finally
      {
        folder.Delete(true);
      }
    });

  private static Mock<IEditorDialogService> CreateDialogs(IStorageFile? file)
  {
    var dialogs = new Mock<IEditorDialogService>();
    dialogs.Setup(d => d.SaveFileAsync(It.IsAny<string>())).ReturnsAsync(file);
    dialogs.Setup(d => d.ShowMessageAsync(It.IsAny<string>(), It.IsAny<string>())).Returns(Task.CompletedTask);
    return dialogs;
  }

  private static EditorViewModel CreateEditor()
  {
    var settings = new Mock<ISettingsService>();
    settings
      .SetupGet(s => s.Ide)
      .Returns(IdeSettings.Default with { TrimTrailingWhitespaceOnSave = true });
    settings.Setup(s => s.ReadAddinOptions("Compiler")).Returns(new Dictionary<string, string> { ["Path"] = "compiler" });

    return new EditorViewModel(settings.Object);
  }

  private static async Task ExecuteAsync(MainWindowViewModel shell, DelegateCommand command)
  {
    var completed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

    shell.PropertyChanged += (_, e) =>
    {
      if (e.PropertyName == nameof(shell.IsBusy) && !shell.IsBusy)
        completed.TrySetResult();
    };

    command.Execute();
    await completed.Task.WaitAsync(TimeSpan.FromSeconds(5));
  }
}
