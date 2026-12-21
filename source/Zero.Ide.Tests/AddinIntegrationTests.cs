// Copyright Xeno Innovations, Inc. 2026
// See the LICENSE file in the project root for more information.

using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Dock.Avalonia.Controls;
using Moq;
using Prism.Commands;
using Prism.Dialogs;
using Prism.Mvvm;
using Zero.Ide.Addins;
using Zero.Ide.Docking;
using Zero.Ide.Events;
using Zero.Ide.Services;
using Zero.Ide.Templates;
using Zero.Ide.ViewModels;

namespace Zero.Ide.Tests;

/// <summary>Verifies discovery and docked interactions for the packaged add-ins.</summary>
[TestClass]
[DoNotParallelize]
public class AddinIntegrationTests
{
  public TestContext TestContext { get; set; }

  /// <summary>Loads the sample through the real registry and checks the rendered dock panel after a Lite.EventIPC notification.</summary>
  [TestMethod]
  public async Task BuildMonitorDiscoversAndRendersCompilerResultAsync()
  {
    using var registry = new TemporaryDirectory();
    using var host = new AddinHost();
    var command = host.Discover(registry.Path, AppContext.BaseDirectory, System.IO.Path.Combine(registry.Path, "Packages"))
      .Single(item => item.Label == "Build Monitor");

    await HeadlessTest.RunAsync(async () =>
    {
      using var events = new IdeEventService();
      using var shell = new MainWindowViewModel(new EditorViewModel(), Mock.Of<IEditorDialogService>(), events: events);
      var context = new AddinContext(shell.DockFactory, events);

      var window = new Window
      {
        Width = 1000,
        Height = 700,
        Content = new DockControl { Layout = shell.Layout, Factory = shell.DockFactory, InitializeFactory = false, InitializeLayout = false },
      };

      try
      {
        window.Show();
        command.Execute(context);
        window.UpdateLayout();
        Dispatcher.UIThread.RunJobs();

        var view = window.GetVisualDescendants().OfType<Views.AddinTextPanelView>().Single();
        var panel = (AddinTextPanel)view.DataContext!;
        Assert.Contains("Build a source file", panel.Text);

        shell.DockFactory.CloseDockable(panel);
        command.Execute(context);
        window.UpdateLayout();
        Dispatcher.UIThread.RunJobs();
        Assert.AreSame(panel, window.GetVisualDescendants().OfType<Views.AddinTextPanelView>().Single().DataContext);

        var updated = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        ((INotifyPropertyChanged)panel).PropertyChanged += (_, args) =>
        {
          if (args.PropertyName == nameof(panel.Text))
            updated.TrySetResult();
        };
        events.Publish(new BuildCompletedEvent(Guid.NewGuid(), System.IO.Path.GetFullPath("sample.zasm"),
          "Debug", BuildExecutionMode.Build, false, new CompilerResult(0, "Compiler output", "sample.exe"), null));

        await updated.Task.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.Contains("Succeeded", ((SelectableTextBlock)window.GetVisualDescendants().OfType<Views.AddinTextPanelView>().Single().Content!).Text ?? string.Empty);
        Assert.Contains("Compiler output", panel.Text);
      }
      finally
      {
        host.Dispose();
        window.Close();
      }
    });
  }

  /// <summary>Exercises a third-party XML-only package, including file reuse and an invalid sibling contribution.</summary>
  [TestMethod]
  public void ExternalAddinProvidesProjectAndFileTemplates()
  {
    using var directory = new TemporaryDirectory();
    var packages = Directory.CreateDirectory(Path.Combine(directory.Path, "packages")).FullName;
    var addon = Directory.CreateDirectory(Path.Combine(packages, "ThirdParty")).FullName;
    File.WriteAllText(Path.Combine(addon, "Example.addin.xml"), """
      <Addin id="Example.Templates" version="1.0">
        <Dependencies><Addin id="Zero.Ide" version="1.0" /></Dependencies>
        <Extension path="/Zero/Ide/FileTemplates">
          <FileTemplate id="Example.Main" file="Main.xft.xml" />
          <FileTemplate id="Example.Note" file="Note.xft.xml" />
        </Extension>
        <Extension path="/Zero/Ide/ProjectTemplates">
          <ProjectTemplate id="Example.Missing" file="Missing.xpt.xml" />
          <ProjectTemplate id="Example.App" file="App.xpt.xml" />
        </Extension>
      </Addin>
      """);

    File.WriteAllText(Path.Combine(addon, "Note.xft.xml"), """
      <Template>
        <TemplateConfiguration><_Name>Note</_Name><Category>Examples</Category></TemplateConfiguration>
        <TemplateFiles><File name="${Name}.note">${FileName}</File></TemplateFiles>
      </Template>
      """);

    File.WriteAllText(Path.Combine(addon, "Main.xft.xml"), """
      <Template><TemplateFiles><File src="main.txt" /></TemplateFiles></Template>
      """);

    File.WriteAllText(Path.Combine(addon, "main.txt"), "; ${ProjectName} in ${SolutionName}\nstart:\n  ret");
    File.WriteAllText(Path.Combine(addon, "App.xpt.xml"), """
      <Template>
        <TemplateConfiguration><_Name>Demo</_Name><Category>Examples</Category></TemplateConfiguration>
        <Combine>
          <Project type="zproj">
            <Files>
              <FileTemplateReference TemplateID="Example.Main" name="src/main.zasm" />
              <File name="README.md">${ProjectName}</File>
            </Files>
          </Project>
        </Combine>
      </Template>
      """);

    using var host = new AddinHost();
    host.Discover(Path.Combine(directory.Path, "registry"), AppContext.BaseDirectory, packages);
    var note = host.GetFileTemplates().Single(t => t.Id == "Example.Note");
    Assert.AreEqual(".note", note.Extension);
    Assert.AreEqual("Todo.note", note.ExpandContent("Todo.note", "App", "Workspace"));
    Assert.Contains(file => file.Extension == ".txt", host.GetFileTemplates());
    Assert.DoesNotContain(t => t.Id == "Example.Main", host.GetFileTemplates());

    var template = host.GetProjectTemplates().Single(t => t.Id == "Example.App");
    var plan = ProjectPlan.Prepare(template, directory.Path, "Sample & Co", "Demo", false);
    var project = host.Workspaces.Load(plan.Create()).StartupProject!;

    Assert.AreEqual("Demo", File.ReadAllText(project.Files.Single()));
    Assert.Contains("Demo in Sample & Co", File.ReadAllText(project.EntryPath));
    Assert.ThrowsExactly<InvalidDataException>(() => TemplatePath.Validate("src/../../escape"));
  }

  /// <summary>Verifies manifest discovery and the rendered Git panel follow the current workspace and show real Git changes.</summary>
  [TestMethod]
  public async Task GitPanelShowsCurrentWorkspaceBranchAndChangesAsync()
  {
    using var fixture = new TemporaryDirectory();
    var workspace = Directory.CreateDirectory(Path.Combine(fixture.Path, "workspace with spaces")).FullName;
    var outside = Directory.CreateDirectory(Path.Combine(fixture.Path, "ordinary folder")).FullName;

    await RunGitAsync(workspace, "init", "--initial-branch=topic");
    await RunGitAsync(workspace, "config", "user.name", "IDE Test");
    await RunGitAsync(workspace, "config", "user.email", "ide@example.invalid");
    await RunGitAsync(workspace, "config", "commit.gpgsign", "false");
    await RunGitAsync(workspace, "config", "core.hooksPath", Path.Combine(fixture.Path, "no-hooks"));

    File.WriteAllText(Path.Combine(workspace, "tracked.zasm"), "ret");
    File.WriteAllText(Path.Combine(workspace, "old name.zasm"), "nop");

    await RunGitAsync(workspace, "add", ".");
    await RunGitAsync(workspace, "commit", "-m", "Fixture");

    File.AppendAllText(Path.Combine(workspace, "tracked.zasm"), "\nnop");

    await RunGitAsync(workspace, "add", "tracked.zasm");

    File.AppendAllText(Path.Combine(workspace, "tracked.zasm"), "\nint3");
    File.WriteAllText(Path.Combine(workspace, "café.zasm"), "ret");

    await RunGitAsync(workspace, "mv", "old name.zasm", "new name.zasm");

    using var host = new AddinHost();
    var command = host.Discover(Path.Combine(fixture.Path, "registry"), AppContext.BaseDirectory, Path.Combine(fixture.Path, "packages"))
      .Single(item => item.Label == "Git");

    var baseline = host.GetEditorChangeBaselineProvider();
    Assert.IsNotNull(baseline);
    Assert.AreEqual("ret", await baseline.ReadBaselineAsync(Path.Combine(workspace, "tracked.zasm"), default));
    Assert.AreEqual(string.Empty, await baseline.ReadBaselineAsync(Path.Combine(workspace, "café.zasm"), default));
    Assert.AreEqual("nop", await baseline.ReadBaselineAsync(Path.Combine(workspace, "new name.zasm"), default));
    Assert.IsNull(await baseline.ReadBaselineAsync(Path.Combine(outside, "local.zasm"), default));

    await HeadlessTest.RunAsync(async () =>
    {
      using var events = new IdeEventService();
      var dialogs = new Mock<IEditorDialogService>();
      dialogs.SetupSequence(d => d.OpenFolderAsync()).ReturnsAsync(workspace).ReturnsAsync(outside);
      using var shell = new MainWindowViewModel(new EditorViewModel(), dialogs.Object, events: events);
      var context = new AddinContext(shell.DockFactory, events, () => shell.SolutionExplorer.WorkspacePath);
      var window = new Window
      {
        Width = 1000,
        Height = 700,
        Content = new DockControl { Layout = shell.Layout, Factory = shell.DockFactory, InitializeFactory = false, InitializeLayout = false },
      };

      try
      {
        window.Show();
        command.Execute(context);
        window.UpdateLayout();
        Dispatcher.UIThread.RunJobs();

        var view = window.GetVisualDescendants().OfType<Views.AddinTreePanelView>().Single();
        var panel = (AddinTreePanel)view.DataContext!;
        Assert.Contains("Open a workspace folder", panel.Text);

        await WaitForPanelAsync(panel, "Branch: topic", shell.CmdOpenFolder.Execute);
        Assert.AreEqual("Staged (2)", panel.Items[0].Label);
        Assert.AreEqual("Unstaged (2)", panel.Items[1].Label);
        Assert.IsTrue(panel.Items[0].Children!.Any(item => item.Label == "old name.zasm → new name.zasm — Renamed"));
        Assert.IsTrue(panel.Items[1].Children!.Any(item => item.Label == "café.zasm — Untracked"));

        var staged = await OpenDiffAsync(window, "Staged (2)", "tracked.zasm — Modified", "HEAD");
        Assert.AreEqual("Index", staged.Diff.RightTitle);
        Assert.IsTrue(staged.Diff.Rows.Any(row => row.Added && row.Right.EndsWith("nop", StringComparison.Ordinal)));
        Assert.IsFalse(staged.Diff.Rows.Any(row => row.Right.Contains("int3", StringComparison.Ordinal)));
        Assert.IsFalse(shell.HasActiveDocument);

        var unstaged = await OpenDiffAsync(window, "Unstaged (2)", "tracked.zasm — Modified", "Index");
        Assert.AreEqual("Working tree", unstaged.Diff.RightTitle);
        Assert.IsTrue(unstaged.Diff.Rows.Any(row => row.Added && row.Right.EndsWith("int3", StringComparison.Ordinal)));
        Assert.AreNotSame(staged, unstaged);

        var untracked = await OpenDiffAsync(window, "Unstaged (2)", "café.zasm — Untracked", "New file");
        Assert.IsTrue(untracked.Diff.Rows.Any(row => row.Added && row.Right.EndsWith("ret", StringComparison.Ordinal)));
        var documentDock = untracked.Owner!;
        Assert.IsTrue(shell.CmdCloseDocument.CanExecute());
        shell.CmdCloseDocument.Execute();
        Assert.IsFalse(((Dock.Model.Core.IDock)documentDock).VisibleDockables!.Contains(untracked));

        await UseGitMenuAsync(window, panel, "Unstaged (2)", "café.zasm — Untracked", "Stage", "Staged (3)");
        Assert.IsTrue(panel.Items[0].Children!.Any(item => item.Label == "café.zasm — Added"));
        await UseGitMenuAsync(window, panel, "Staged (3)", "café.zasm — Added", "Unstage", "Staged (2)");
        Assert.IsTrue(panel.Items[1].Children!.Any(item => item.Label == "café.zasm — Untracked"));

        await UseGitMenuAsync(window, panel, "Staged (2)", "old name.zasm → new name.zasm — Renamed", "Unstage", "Staged (1)");
        Assert.IsTrue(panel.Items[1].Children!.Any(item => item.Label == "old name.zasm — Deleted"));
        Assert.IsTrue(panel.Items[1].Children!.Any(item => item.Label == "new name.zasm — Untracked"));
        Assert.AreEqual("nop", File.ReadAllText(Path.Combine(workspace, "new name.zasm")));

        var message = view.FindControl<TextBox>("PanelInput")!;
        var commit = view.FindControl<Button>("PanelSubmit")!;
        Assert.AreEqual("Commit", commit.Content);
        Assert.IsFalse(commit.IsEffectivelyEnabled);
        const string commitMessage = "Update the staged file\n\nKeep working tree edits.";
        message.Text = commitMessage;
        window.UpdateLayout();
        Dispatcher.UIThread.RunJobs();
        Assert.IsTrue(commit.IsEffectivelyEnabled);

        var indexLock = Path.Combine(workspace, ".git", "index.lock");
        File.WriteAllText(indexLock, string.Empty);
        try
        {
          await WaitForPanelAsync(panel, "Unable to commit staged files", ClickCommit);
          Assert.AreEqual(commitMessage, message.Text);
          Assert.AreEqual("Staged (1)", panel.Items[0].Label);
        }
        finally
        {
          File.Delete(indexLock);
        }

        await WaitForPanelAsync(panel, "Committed staged files.", ClickCommit);
        Assert.AreEqual(string.Empty, message.Text);
        Assert.AreEqual("Staged (0)", panel.Items[0].Label);
        Assert.IsTrue(panel.Items[1].Children!.Any(item => item.Label == "tracked.zasm — Modified"));
        message.Text = "Another commit";
        Assert.IsFalse(commit.IsEffectivelyEnabled);
        Assert.AreEqual(commitMessage, (await RunGitAsync(workspace, "log", "-1", "--format=%B")).TrimEnd().Replace("\r\n", "\n"));
        Assert.AreEqual("ret\nnop", await RunGitAsync(workspace, "show", "HEAD:tracked.zasm"));

        await WaitForPanelAsync(panel, "not in a Git repository", shell.CmdOpenFolder.Execute);
        Assert.DoesNotContain("Branch: topic", panel.Text);
        Assert.IsEmpty(panel.Items);

        void ClickCommit()
        {
          window.UpdateLayout();
          var position = commit.TranslatePoint(new Point(commit.Bounds.Width / 2, commit.Bounds.Height / 2), window)!.Value;
          window.MouseDown(position, MouseButton.Left);
          window.MouseUp(position, MouseButton.Left);
        }
      }
      finally
      {
        host.Dispose();
        window.Close();
      }
    });
  }

  /// <summary>Verifies template selection, draft creation and persistence in a selected non-startup project.</summary>
  [TestMethod]
  public async Task NewFileUsesSelectedProjectAndPreservesStartupAsync()
  {
    using var directory = new TemporaryDirectory();
    using var host = new AddinHost();
    host.Discover(Path.Combine(directory.Path, "registry"), AppContext.BaseDirectory, Path.Combine(directory.Path, "packages"));
    var solution = Path.Combine(directory.Path, "Example.zero");
    var target = Path.Combine(directory.Path, "Second.zproj");
    var first = Path.Combine(directory.Path, "First.nsisproj");
    File.WriteAllText(first, """<Project><Startup Path="setup.nsi" /></Project>""");
    File.WriteAllText(target, """<Project><Entry Path="main.zasm" /></Project>""");
    File.WriteAllText(solution, """
      <Solution StartupProject="First.nsisproj">
        <Project Path="First.nsisproj" />
        <Project Path="Second.zproj" />
      </Solution>
      """);

    await HeadlessTest.RunAsync(async () =>
    {
      var model = new NewFileDialogViewModel(host);
      var window = new Views.NewFileDialogWindow { Content = new Views.NewFileDialogView { DataContext = model } };
      IDialogResult? result = null;
      DialogUtilities.InitializeListener(model, (IDialogResult value) => result = value);
      try
      {
        model.OnDialogOpened(new DialogParameters
        {
          { NewFileDialogViewModel.ProjectKey, target },
          { NewFileDialogViewModel.SolutionKey, solution },
          { EditorDialogService.FileNameKey, "Utility" },
        });
        window.Show();
        Dispatcher.UIThread.RunJobs();
        Assert.IsTrue(model.AddToProject);
        model.Category = "ZASM";
        model.SelectedTemplate = model.Templates.Single(t => t.Id == "Zero.Ide.ZeroCompiler.Console.File");
        Assert.AreEqual("Utility.zasm", model.FileName);
        model.Name = "../outside";
        Assert.IsFalse(model.CmdCreate.CanExecute());
        model.Name = "Utility.zasm";
        model.AddToProject = false;
        await model.CmdCreate.Execute(null);
        var draft = result!.Parameters.GetValue<NewFileResult>(NewFileDialogViewModel.ResultKey);
        Assert.IsNull(draft.Path);
        Assert.Contains("Hello Zero!", draft.Content);
        var path = Path.Combine(directory.Path, draft.Name);
        Assert.IsFalse(File.Exists(path));

        var dialogs = new Mock<IEditorDialogService>();
        using var shell = new MainWindowViewModel(new EditorViewModel(), dialogs.Object,
          recentWorkspaces: new RecentWorkspaceService(Path.Combine(directory.Path, "history.json")));
        await shell.OpenWorkspaceFileAsync(solution);
        var explorer = shell.SolutionExplorer;
        var selected = explorer.Roots[0].Children[1];
        explorer.SelectedNode = selected;
        Assert.IsFalse(selected.Children.Any(child => child.Path == path));

        model.AddToProject = true;
        await model.CmdCreate.Execute(null);
        var added = result!.Parameters.GetValue<NewFileResult>(NewFileDialogViewModel.ResultKey);
        Assert.AreEqual(path, added.Path);
        Assert.AreEqual(draft.Content, File.ReadAllText(path));
        Assert.AreEqual(path, host.Workspaces.Load(target).StartupProject!.Files.Single());
        Assert.AreEqual(first, host.Workspaces.Load(solution).StartupProject!.Path);
        Assert.IsEmpty(host.Workspaces.Load(first).StartupProject!.Files);
        var original = File.ReadAllText(target);
        await model.CmdCreate.Execute(null);
        Assert.Contains("already part", model.Error);
        Assert.AreEqual(original, File.ReadAllText(target));
        var existing = Path.Combine(directory.Path, "existing.zasm");
        File.WriteAllText(existing, "keep this");
        model.Name = "existing";
        await model.CmdCreate.Execute(null);
        Assert.IsFalse(string.IsNullOrEmpty(model.Error));
        Assert.AreEqual("keep this", File.ReadAllText(existing));
        Assert.AreEqual(original, File.ReadAllText(target));

        dialogs.Setup(d => d.ShowNewFileAsync(target, solution, It.IsAny<string>())).ReturnsAsync(added);
        var storage = new Mock<IStorageFile>();
        storage.SetupGet(f => f.Path).Returns(new Uri(path));
        storage.SetupGet(f => f.Name).Returns(added.Name);
        storage.Setup(f => f.OpenReadAsync()).ReturnsAsync(() => File.OpenRead(path));
        dialogs.Setup(d => d.GetLocalFileAsync(path)).ReturnsAsync(storage.Object);
        Assert.IsTrue(explorer.CanAddFile);
        Assert.AreSame(shell.CmdNew, explorer.CmdNewFile);
        explorer.CmdNewFile!.Execute();
        var timer = Stopwatch.StartNew();
        while (shell.IsBusy && timer.Elapsed < TimeSpan.FromSeconds(5))
          await Task.Delay(10, TestContext.CancellationToken);
        Assert.AreEqual(added.Name, shell.Editor.FileName);
        Assert.AreEqual(added.Content, shell.Editor.Text);
        Assert.IsFalse(shell.Editor.IsModified);
        Assert.IsTrue(explorer.Roots[0].Children[0].IsStartupProject);
        Assert.AreEqual(1, selected.Children.Count(child => child.Path == path));
      }
      finally
      {
        window.Close();
      }
    });
  }

  /// <summary>Verifies packaged project and file template discovery, preview, creation and workspace loading.</summary>
  [TestMethod]
  public async Task NewProjectWizardCreatesBundledTemplatesAsync()
  {
    using var directory = new TemporaryDirectory();
    using var host = new AddinHost();
    host.Discover(Path.Combine(directory.Path, "registry"), AppContext.BaseDirectory, Path.Combine(directory.Path, "packages"));
    var templates = host.GetProjectTemplates();
    var console = templates.Single(t => t.Id == "Zero.Ide.ZeroCompiler.Console");
    foreach (var template in templates)
    {
      var nested = template == console;
      var plan = ProjectPlan.Prepare(template, directory.Path, template.Name, "My App", nested);
      var path = plan.Create();
      var workspace = host.Workspaces.Load(path);
      Assert.IsNotNull(workspace.StartupProject);
      Assert.IsTrue(File.Exists(workspace.StartupProject.EntryPath));
      Assert.AreEqual(Path.Combine(plan.DirectoryPath, nested ? "My App" : "", "My App" + template.FileExtension),
        workspace.StartupProject.Path);
      var source = File.ReadAllText(workspace.StartupProject.EntryPath);
      if (nested)
        Assert.Contains("Hello Zero!", source);
      Assert.ThrowsExactly<IOException>(() => plan.Create());
      Assert.AreEqual(source, File.ReadAllText(workspace.StartupProject.EntryPath));
    }

    Assert.IsTrue(templates.Any(t => t.FileExtension == ".nsisproj"));
    Assert.ThrowsExactly<InvalidDataException>(() => ProjectPlan.Prepare(console, directory.Path, "../escape", "Test", true));

    await HeadlessTest.RunAsync(async () =>
    {
      var model = new NewProjectDialogViewModel(host) { Category = console.Category, Location = directory.Path };
      var view = new Views.NewProjectDialogView { DataContext = model };
      var window = new Views.NewProjectDialogWindow { Content = view };
      try
      {
        window.Show();
        Dispatcher.UIThread.RunJobs();
        Assert.IsTrue(model.CmdNext.CanExecute());
        await model.CmdNext.Execute(null);
        Assert.IsTrue(model.IsConfiguring);
        Assert.IsFalse(model.CmdNext.CanExecute());
        model.ProjectName = "My Project";
        Assert.AreEqual(model.ProjectName, model.SolutionName);
        model.SolutionName = "My Solution";
        model.ProjectName = "App";
        var solution = model.Preview.Single().Children.Single();
        Assert.AreEqual("My Solution.zero", solution.Children[0].Name);
        CollectionAssert.AreEquivalent(new[] { "App.zproj", "App.zasm" },
          solution.Children[1].Children.Select(child => child.Name).ToArray());
        model.CmdPrevious.Execute();
        Assert.IsFalse(model.IsConfiguring);
        Assert.IsFalse(Directory.Exists(Path.Combine(directory.Path, "My Solution")));
        await model.CmdNext.Execute(null);
        model.SolutionName = console.Name;
        await model.CmdNext.Execute(null);
        Assert.Contains("already exists", model.Error);

        IDialogResult? result = null;
        DialogUtilities.InitializeListener(model, (IDialogResult value) => result = value);
        model.SolutionName = "My Solution";
        model.Nested = false;
        await model.CmdNext.Execute(null);
        Assert.IsNotNull(result, model.Error);
        Assert.AreEqual(ButtonResult.OK, result.Result);
        var solutionPath = result.Parameters.GetValue<string>(NewProjectDialogViewModel.SolutionPathKey);
        Assert.AreEqual(Path.Combine(directory.Path, "My Solution", "My Solution.zero"), solutionPath);
        var workspace = host.Workspaces.Load(solutionPath);
        Assert.AreEqual(Path.Combine(directory.Path, "My Solution", "App.zasm"), workspace.StartupProject!.EntryPath);
      }
      finally
      {
        window.Close();
      }
    });
  }

  [TestMethod]
  public void RecentWorkspacesKeepsTenUniqueEntriesAcrossSessions()
  {
    using var fixture = new TemporaryDirectory();
    var historyPath = Path.Combine(fixture.Path, "recent.json");
    var recent = new RecentWorkspaceService(historyPath);
    for (var i = 0; i < 12; i++)
      recent.Record(Path.Combine(fixture.Path, $"workspace-{i}"), isFolder: true);

    var reopened = Path.Combine(fixture.Path, "workspace-2");
    recent.Record(reopened + Path.DirectorySeparatorChar, isFolder: true);
    var restored = new RecentWorkspaceService(historyPath);

    Assert.HasCount(10, restored.Items);
    Assert.AreEqual(reopened, restored.Items[0].Path);
    Assert.DoesNotContain(item => Path.GetFileName(item.Path) == "workspace-1", restored.Items);
    Assert.AreSequenceEqual(recent.Items.ToArray(), restored.Items.ToArray());
  }

  /// <summary>Verifies the main window opens a launch path with spaces after startup.</summary>
  /// <param name="fileName">The file to open at startup.</param>
  /// <param name="isWorkspace">Whether the file should open in Solution Explorer.</param>
  [TestMethod]
  [DataRow("Example Solution.zero", true)]
  [DataRow("Example Project.zproj", true)]
  [DataRow("Example Assembly.ZASM", false)]
  [DataRow("Example Source.zsrc", false)]
  public async Task StartupFileOpensInTheAppropriateViewAsync(string fileName, bool isWorkspace)
  {
    await HeadlessTest.RunAsync(async () =>
    {
      const string sourceText = "; Source received at startup";

      var fixture = Directory.CreateTempSubdirectory("Zero IDE startup ");
      var path = Path.Combine(fixture.FullName, fileName);

      try
      {
        var project = Path.Combine(fixture.FullName, "Example Project.zproj");
        File.WriteAllText(project, """<Project><Entry Path="main.zasm" /></Project>""");
        var solution = Path.Combine(fixture.FullName, "Example Solution.zero");

        File.WriteAllText(solution, """<Solution><Project Path="Example Project.zproj" /></Solution>""");
        var dialogs = new Mock<IEditorDialogService>(MockBehavior.Strict);

        if (!isWorkspace)
        {
          File.WriteAllText(path, sourceText);
          var source = new Mock<IStorageFile>();
          source.SetupGet(file => file.Path).Returns(new Uri(path));
          source.SetupGet(file => file.Name).Returns(fileName);
          source.Setup(file => file.OpenReadAsync()).ReturnsAsync(() => File.OpenRead(path));
          dialogs.Setup(dialog => dialog.GetLocalFileAsync(path)).ReturnsAsync(source.Object);
        }

        var recent = new RecentWorkspaceService(Path.Combine(fixture.FullName, "history.json"));
        using var shell = new MainWindowViewModel(new EditorViewModel(), dialogs.Object, recentWorkspaces: recent);
        ViewModelLocationProvider.SetDefaultViewModelFactory(type => type == typeof(MainWindowViewModel)
          ? shell
          : Activator.CreateInstance(type)!);

        Views.MainWindow? window = null;

        try
        {
          var opened = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
          shell.PropertyChanged += (_, e) =>
          {
            if (e.PropertyName == nameof(shell.IsBusy) && !shell.IsBusy)
              opened.TrySetResult();
          };

          window = new Views.MainWindow { StartupFilePath = path };
          window.Show();

          await opened.Task.WaitAsync(TimeSpan.FromSeconds(5), TestContext.CancellationToken);

          if (isWorkspace)
          {
            Assert.AreEqual(path, shell.SolutionExplorer.Roots.Single().Path);
            Assert.IsTrue(shell.HasBuildTarget);
          }
          else
          {
            Assert.AreEqual(fileName, shell.ActiveDocument?.Editor.FileName);
            Assert.AreEqual(sourceText, shell.ActiveDocument?.Editor.Text);
          }
        }
        finally
        {
          window?.Close();
          Dispatcher.UIThread.RunJobs();
          ViewModelLocationProvider.SetDefaultViewModelFactory(type => Activator.CreateInstance(type)!);
        }
      }
      finally
      {
        File.Delete(Path.Combine(fixture.FullName, "Example Project.zproj"));
        File.Delete(Path.Combine(fixture.FullName, "Example Solution.zero"));

        if (!isWorkspace)
          File.Delete(path);

        File.Delete(Path.Combine(fixture.FullName, "history.json"));
        fixture.Delete();
      }
    });
  }

  [TestMethod]
  [DataRow(true, "Welcome to Zero IDE")]
  [DataRow(false, "Welcome to Zero IDE")]
  public async Task WelcomePageCreatesAndReopensWorkspacesAsync(bool useAddin, string heading)
  {
    using var fixture = new TemporaryDirectory();
    using var host = useAddin ? new AddinHost() : null;
    host?.Discover(Path.Combine(fixture.Path, "registry"), AppContext.BaseDirectory, Path.Combine(fixture.Path, "packages"));

    await HeadlessTest.RunAsync(async () =>
    {
      var projectPath = Path.Combine(fixture.Path, "Example.zproj");
      var solutionPath = Path.Combine(fixture.Path, "Example.zero");
      File.WriteAllText(solutionPath, """<Solution><Project Path="Example.zproj" /></Solution>""");

      var workspacePath = Directory.CreateDirectory(Path.Combine(fixture.Path, "workspace")).FullName;
      var historyPath = Path.Combine(fixture.Path, "workspace-history.json");
      var recent = new RecentWorkspaceService(historyPath);
      var dialogs = new Mock<IEditorDialogService>();

      File.WriteAllText(projectPath, """<Project><Entry Path="Example.zasm" /></Project>""");
      dialogs.Setup(d => d.ShowNewProjectAsync()).ReturnsAsync(solutionPath);
      dialogs.Setup(d => d.OpenProjectOrSolutionAsync()).ReturnsAsync(StorageFile(projectPath));
      dialogs.Setup(d => d.OpenFolderAsync()).ReturnsAsync(workspacePath);

      using var shell = new MainWindowViewModel(new EditorViewModel(), dialogs.Object, recentWorkspaces: recent);
      ViewModelLocationProvider.SetDefaultViewModelFactory(type => type == typeof(MainWindowViewModel)
        ? shell
        : Activator.CreateInstance(type)!);

      Views.MainWindow? window = null;

      try
      {
        window = new Views.MainWindow { Addins = host };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();

        var menu = window.FindControl<MenuItem>("WelcomePageMenuItem")!;
        Assert.AreEqual(useAddin, window.GetVisualDescendants().OfType<Views.WelcomePageView>().Any());

        if (useAddin)
          Assert.IsEmpty(shell.Documents);

        menu.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();

        var view = window.GetVisualDescendants().OfType<Views.WelcomePageView>().Single();
        Assert.Contains(block => block.Text == heading, view.GetVisualDescendants().OfType<TextBlock>());
        Assert.Contains(block => block.Text == "No news is good news...", view.GetVisualDescendants().OfType<TextBlock>());

        var newsSettings = view.FindControl<Button>("NewsSettingsButton")!;
        Assert.AreEqual(useAddin, newsSettings.IsEnabled);

        if (useAddin)
        {
          newsSettings.Command!.Execute(null);
          dialogs.Verify(d => d.ShowOptionsAsync("welcome-page"), Times.Once);
        }

        Assert.Contains(block => block.Text == "Coming soon...", view.GetVisualDescendants().OfType<TextBlock>());
        Assert.IsNull(shell.ActiveDocument);
        Assert.IsTrue(shell.CmdCloseDocument.CanExecute());
        Assert.IsFalse(shell.CmdSave.CanExecute());

        await RunCommandAsync(() => view.FindControl<Button>("NewProjectButton")!.Command!.Execute(null));
        dialogs.Verify(d => d.ShowNewProjectAsync(), Times.Once);
        Assert.AreEqual(solutionPath, shell.SolutionExplorer.Roots[0].Path);

        async Task<Views.WelcomePageView> CloseAndReturnToWelcomeAsync()
        {
          Dispatcher.UIThread.RunJobs();
          window.UpdateLayout();
          Assert.IsEmpty(window.GetVisualDescendants().OfType<Views.WelcomePageView>());
          Assert.IsTrue(shell.CmdCloseSolution.CanExecute());

          await RunCommandAsync(shell.CmdCloseSolution.Execute);
          Dispatcher.UIThread.RunJobs();
          window.UpdateLayout();
          return window.GetVisualDescendants().OfType<Views.WelcomePageView>().Single();
        }

        view = await CloseAndReturnToWelcomeAsync();
        await RunCommandAsync(() => view.FindControl<Button>("OpenProjectButton")!.Command!.Execute(null));
        view = await CloseAndReturnToWelcomeAsync();
        await RunCommandAsync(shell.CmdOpenFolder.Execute);
        Assert.AreSequenceEqual(new[] { workspacePath, projectPath, solutionPath }, recent.Items.Select(item => item.Path).ToArray());

        foreach (var path in new[] { solutionPath, projectPath, workspacePath })
        {
          Dispatcher.UIThread.RunJobs();
          window.UpdateLayout();
          var button = view.GetVisualDescendants().OfType<Button>()
            .Single(control => control.CommandParameter is RecentWorkspace item && item.Path == path);

          Assert.IsInstanceOfType<AsyncDelegateCommand<RecentWorkspace>>(button.Command);

          await ((AsyncDelegateCommand<RecentWorkspace>)button.Command).Execute((RecentWorkspace)button.CommandParameter!, null);
          Assert.AreEqual(path, shell.SolutionExplorer.Roots[0].Path);
          Assert.AreEqual(path, recent.Items[0].Path);
          if (path != workspacePath)
            view = await CloseAndReturnToWelcomeAsync();
        }

        Assert.AreSequenceEqual([.. recent.Items], [.. new RecentWorkspaceService(historyPath).Items]);

        dialogs.Setup(d => d.ShowNewFileAsync(It.IsAny<string?>(), It.IsAny<string?>(), It.IsAny<string>()))
          .ReturnsAsync(new NewFileResult("Untitled.zasm", ""));
        shell.CmdNew.Execute();

        Assert.IsNotNull(shell.ActiveDocument);
        Assert.HasCount(useAddin ? 1 : 2, shell.Documents);

        menu.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
        Assert.IsNull(shell.ActiveDocument);

        shell.CmdCloseDocument.Execute();
        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();
        Assert.IsEmpty(window.GetVisualDescendants().OfType<Views.WelcomePageView>());
        Assert.IsNotNull(shell.ActiveDocument);
      }
      finally
      {
        window?.Close();
        Dispatcher.UIThread.RunJobs();
        ViewModelLocationProvider.SetDefaultViewModelFactory(type => Activator.CreateInstance(type)!);
      }

      async Task RunCommandAsync(Action execute)
      {
        execute();
        var deadline = Stopwatch.StartNew();
        while (shell.IsBusy && deadline.Elapsed < TimeSpan.FromSeconds(5))
          await Task.Delay(10, TestContext.CancellationToken);

        Assert.IsFalse(shell.IsBusy);
      }
    });

    static IStorageFile StorageFile(string path) =>
      Mock.Of<IStorageFile>(file => file.Path == new Uri(path) && file.Name == Path.GetFileName(path));
  }

  /// <summary>Finds a rendered file row and its input position in the window.</summary>
  /// <param name="window">The headless window containing the tree.</param>
  /// <param name="section">The heading containing the file.</param>
  /// <param name="label">The displayed file label.</param>
  /// <returns>The file row and a point within its label.</returns>
  private static (TreeViewItem Item, Point Position) FindFileRow(Window window, string section, string label)
  {
    Dispatcher.UIThread.RunJobs();
    window.UpdateLayout();

    var item = window.GetVisualDescendants().OfType<TreeViewItem>()
      .Single(node => node.DataContext is global::Zero.Ide.Extensibility.IdeTreeItem { Label: var name } && name == label &&
        node.FindAncestorOfType<TreeViewItem>()?.DataContext is global::Zero.Ide.Extensibility.IdeTreeItem { Label: var group } && group == section);

    var text = item.GetVisualDescendants().OfType<TextBlock>().First(block => block.Text == label);
    return (item, text.TranslatePoint(new Point(5, text.Bounds.Height / 2), window)!.Value);
  }

  /// <summary>Double-clicks a rendered file leaf and waits for its diff to appear in the document dock.</summary>
  /// <param name="window">The headless window containing the Git tree and document dock.</param>
  /// <param name="section">The section heading containing the leaf.</param>
  /// <param name="label">The displayed file label.</param>
  /// <param name="leftTitle">The left side heading identifying the expected comparison.</param>
  /// <returns>The docked document displaying the selected file's comparison.</returns>
  private static async Task<AddinDiffDocument> OpenDiffAsync(Window window, string section, string label, string leftTitle)
  {
    var (_, point) = FindFileRow(window, section, label);
    for (var i = 0; i < 2; i++)
    {
      window.MouseDown(point, MouseButton.Left);
      window.MouseUp(point, MouseButton.Left);
    }

    var timer = Stopwatch.StartNew();
    while (timer.Elapsed < TimeSpan.FromSeconds(10))
    {
      window.UpdateLayout();
      if (window.GetVisualDescendants().OfType<Views.AddinDiffView>()
        .FirstOrDefault(view => view.IsEffectivelyVisible)?.DataContext is AddinDiffDocument diff && diff.Diff.LeftTitle == leftTitle)
        return diff;

      await Task.Delay(20);
    }

    Assert.Fail($"No visible diff opened with heading '{leftTitle}'.");
    return null!;
  }

  /// <summary>Runs a Git command in an isolated test repository.</summary>
  /// <param name="directory">The temporary repository directory.</param>
  /// <param name="arguments">The Git arguments to execute.</param>
  /// <returns>The command's standard output.</returns>
  private static async Task<string> RunGitAsync(string directory, params string[] arguments)
  {
    var start = new ProcessStartInfo("git")
    {
      WorkingDirectory = directory,
      UseShellExecute = false,
      RedirectStandardError = true,
      RedirectStandardOutput = true,
    };

    foreach (var argument in arguments)
      start.ArgumentList.Add(argument);

    using var process = Process.Start(start)!;
    var error = process.StandardError.ReadToEndAsync();
    var output = process.StandardOutput.ReadToEndAsync();
    await process.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(10));

    Assert.AreEqual(0, process.ExitCode, await error);
    return await output;
  }

  /// <summary>Uses a rendered file row's context menu and waits for the updated staged count.</summary>
  /// <param name="window">The headless window containing the tree.</param>
  /// <param name="panel">The panel receiving the refreshed Git status.</param>
  /// <param name="section">The heading containing the selected file.</param>
  /// <param name="label">The displayed file label.</param>
  /// <param name="action">The expected action in the menu.</param>
  /// <param name="expectedSection">The new staged heading.</param>
  private static async Task UseGitMenuAsync(Window window, AddinTreePanel panel, string section, string label, string action,
    string expectedSection)
  {
    var (item, point) = FindFileRow(window, section, label);
    window.MouseDown(point, MouseButton.Right);
    window.MouseUp(point, MouseButton.Right);
    Dispatcher.UIThread.RunJobs();

    var menu = item.ContextMenu;
    Assert.IsNotNull(menu);
    Assert.IsTrue(menu.IsOpen);

    var entry = (MenuItem)menu.Items.Single()!;
    Assert.AreEqual(action, entry.Header);
    entry.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
    menu.Close();

    var timer = Stopwatch.StartNew();
    while (panel.Items.FirstOrDefault()?.Label != expectedSection && timer.Elapsed < TimeSpan.FromSeconds(10))
      await Task.Delay(20);

    Assert.AreEqual(expectedSection, panel.Items.FirstOrDefault()?.Label, panel.Text);
  }

  /// <summary>Waits for a triggered workspace operation to update the add-in panel.</summary>
  /// <param name="panel">The docked panel whose text is observed.</param>
  /// <param name="expected">The expected substring of the resulting panel text.</param>
  /// <param name="trigger">The operation that changes the workspace.</param>
  private static async Task WaitForPanelAsync(AddinTextPanel panel, string expected, Action trigger)
  {
    var changed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
    var observable = (INotifyPropertyChanged)panel;
    PropertyChangedEventHandler handler = (_, args) =>
    {
      if (args.PropertyName == nameof(panel.Text) && panel.Text.Contains(expected, StringComparison.Ordinal))
        changed.TrySetResult();
    };
    observable.PropertyChanged += handler;
    try
    {
      trigger();
      await changed.Task.WaitAsync(TimeSpan.FromSeconds(10));
    }
    finally
    {
      observable.PropertyChanged -= handler;
    }
  }

  /// <summary>Owns the isolated add-in registry used by the test.</summary>
  private sealed class TemporaryDirectory : IDisposable
  {
    /// <summary>Gets the absolute path of the registry created just for this test.</summary>
    public string Path { get; } = Directory.CreateTempSubdirectory("zero-addins-test-").FullName;

    /// <summary>Deletes the fixture, including Git objects that are read-only on Windows.</summary>
    public void Dispose()
    {
      if (OperatingSystem.IsWindows())
      {
        foreach (var file in Directory.EnumerateFiles(Path, "*", SearchOption.AllDirectories))
        {
          var attributes = File.GetAttributes(file);
          if ((attributes & FileAttributes.ReadOnly) != 0)
            File.SetAttributes(file, attributes & ~FileAttributes.ReadOnly);
        }
      }

      Directory.Delete(Path, recursive: true);
    }
  }
}
