// Copyright Xeno Innovations, Inc. 2026
// See the LICENSE file in the project root for more information.

using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using Avalonia.Controls;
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
using Zero.Ide.Extensibility;
using Zero.Ide.Extensibility.Commands;
using Zero.Ide.Extensibility.Welcome;
using Zero.Ide.Services.Build;
using Zero.Ide.Services.Dialogs;
using Zero.Ide.Services.Events;
using Zero.Ide.Services.Execution;
using Zero.Ide.Services.Workspace;
using Zero.Ide.Templates;
using Zero.Ide.Tests.Helpers;
using Zero.Ide.ViewModels;
using Zero.Ide.ViewModels.Dialogs;
using Zero.Ide.ViewModels.Editor;
using Zero.Ide.Views.Addins;
using Zero.Ide.Views.Dialogs;
using Zero.Ide.Views.Welcome;
using Pomodoro = Zero.Ide.Addins.Pomodoro;

namespace Zero.Ide.Tests.AddinIntegration;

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
      var context = new AddinContext(shell, events);
      var action = shell.Commands.Register(command, context);
      Assert.IsNotNull(action);
      Assert.AreSame(action, context.Commands.Find("Zero.Ide.Sample.ShowBuildMonitor"));

      var window = new Window
      {
        Width = 1000,
        Height = 700,
        Content = new DockControl { Layout = shell.Layout, Factory = shell.DockFactory, InitializeFactory = false, InitializeLayout = false },
      };

      try
      {
        window.Show();
        Assert.IsTrue(context.Commands.Execute("Zero.Ide.Sample.ShowBuildMonitor"));
        window.UpdateLayout();
        Dispatcher.UIThread.RunJobs();

        var view = window.GetVisualDescendants().OfType<AddinTextPanelView>().Single();
        var panel = (AddinTextPanel)view.DataContext!;
        Assert.Contains("Build a source file", panel.Text);

        shell.DockFactory.CloseDockable(panel);
        command.Execute(context);
        window.UpdateLayout();
        Dispatcher.UIThread.RunJobs();

        Assert.AreSame(panel, window.GetVisualDescendants().OfType<AddinTextPanelView>().Single().DataContext);

        var updated = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        ((INotifyPropertyChanged)panel).PropertyChanged += (_, args) =>
        {
          if (args.PropertyName == nameof(panel.Text))
            updated.TrySetResult();
        };

        // Simulate a build completion event from the compiler add-in.
        events.Publish(
          new BuildCompletedEvent(
            Guid.NewGuid(),
            System.IO.Path.GetFullPath("sample.zasm"),
            "Debug",
            BuildExecutionMode.Build,
            false,
            new CompilerResult(0, "Compiler output", "sample.exe"),
            null));

        await updated.Task.WaitAsync(TimeSpan.FromSeconds(5));

        Assert.Contains("Succeeded", ((SelectableTextBlock)window.GetVisualDescendants().OfType<AddinTextPanelView>().Single().Content!).Text ?? string.Empty);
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
      var window = new NewFileDialogWindow { Content = new NewFileDialogView { DataContext = model } };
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
        using var shell = new MainWindowViewModel(
          new EditorViewModel(),
          dialogs.Object,
          recentWorkspaces: new RecentWorkspaceService(Path.Combine(directory.Path, "history.json")));

        await shell.OpenWorkspaceFileAsync(solution);
        var explorer = shell.SolutionExplorer;
        var selected = explorer.Roots[0].Children[1];
        explorer.SelectedNode = selected;

        Assert.DoesNotContain(child => child.Path == path, selected.Children);

        model.AddToProject = true;
        await model.CmdCreate.Execute(null);
        var added = result!.Parameters.GetValue<NewFileResult>(NewFileDialogViewModel.ResultKey);

        Assert.AreEqual(path, added.Path);
        Assert.AreEqual(draft.Content, File.ReadAllText(path));
        Assert.Contains(path, host.Workspaces.Load(target).StartupProject!.Files);
        Assert.AreEqual(first, host.Workspaces.Load(solution).StartupProject!.Path);

        // Both manifests share this directory and discover the new source independently.
        Assert.Contains(path, host.Workspaces.Load(first).StartupProject!.Files);
        Assert.DoesNotContain("Utility.zasm", File.ReadAllText(target));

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
        Assert.ContainsSingle(child => child.Path == path, selected.Children);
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
    const string declaration = "<?xml version=\"1.0\" encoding=\"utf-8\"?>";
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
      Assert.AreEqual(
        Path.Combine(plan.DirectoryPath, nested ? "My App" : "", "My App" + template.FileExtension),
        workspace.StartupProject.Path);

      Assert.StartsWith(declaration, Encoding.UTF8.GetString(File.ReadAllBytes(path)));
      Assert.StartsWith(declaration, Encoding.UTF8.GetString(File.ReadAllBytes(workspace.StartupProject.Path)));

      var source = File.ReadAllText(workspace.StartupProject.EntryPath);
      if (nested)
        Assert.Contains("Hello Zero!", source);

      Assert.ThrowsExactly<IOException>(() => plan.Create());
      Assert.AreEqual(source, File.ReadAllText(workspace.StartupProject.EntryPath));
    }

    Assert.Contains(t => t.FileExtension == ".nsisproj", templates);
    Assert.ThrowsExactly<InvalidDataException>(() => ProjectPlan.Prepare(console, directory.Path, "../escape", "Test", true));

    await HeadlessTest.RunAsync(async () =>
    {
      var model = new NewProjectDialogViewModel(host) { Category = console.Category, Location = directory.Path };
      var view = new NewProjectDialogView { DataContext = model };
      var window = new NewProjectDialogWindow { Content = view };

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
        Assert.AreSequenceEqual(new[] { "App.zproj", "App.zasm" }, solution.Children[1].Children.Select(child => child.Name).ToArray(), Microsoft.VisualStudio.TestTools.UnitTesting.SequenceOrder.InAnyOrder);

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
        model.UseGit = true;
        model.AddIgnore = true;
        await model.CmdNext.Execute(null);

        Assert.IsNotNull(result, model.Error);
        Assert.AreEqual(ButtonResult.OK, result.Result);

        var solutionPath = result.Parameters.GetValue<string>(NewProjectDialogViewModel.SolutionPathKey);
        Assert.AreEqual(Path.Combine(directory.Path, "My Solution", "My Solution.zero"), solutionPath);

        var solutionDirectory = Path.GetDirectoryName(solutionPath)!;
        Assert.IsTrue(Directory.Exists(Path.Combine(solutionDirectory, ".git")));
        Assert.AreSequenceEqual(
          ["bin/", "obj/", ".zide/"],
          File.ReadAllLines(Path.Combine(solutionDirectory, ".gitignore")));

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
  [DataRow("Example Notes.txt", false)]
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
  public async Task StatusBarSharesWindowCommandsAsync() => await HeadlessTest.RunAsync(() =>
        {
          using var events = new IdeEventService();
          var dialogs = new Mock<IEditorDialogService>();
          using var shell = new MainWindowViewModel(new EditorViewModel(), dialogs.Object, events: events);
          var context = new AddinContext(shell, events);
          var commands = context.Commands;
          Assert.AreSame(shell.Commands, commands);

          Assert.AreSame(shell.CmdSave, commands.Find(IdeCommandId.FileSave));
          Assert.AreSame(shell.CmdStart, commands.Find(IdeCommandId.DebugStart));
          Assert.IsFalse(commands.Execute("Missing.Command"));
          Assert.IsFalse(commands.CanExecute(IdeCommandId.DebugStop));
          Assert.IsFalse(commands.Execute(IdeCommandId.DebugStop));

          var item = new OptionsButton();
          AddinHost.ConfigureStatusBarItem(item, AddinPath.IdeStatusBarRight, context);
          Assert.AreSame(shell.CmdOptions, item.Command);
          item.Activate();
          dialogs.Verify(d => d.ShowOptionsAsync(), Times.Once);

          var duplicate = new AddinCommand(IdeCommandId.ToolsOptions, "Duplicate", _ => Assert.Fail());
          Assert.IsNull(shell.Commands.Register(duplicate, context));
          Assert.IsTrue(commands.Execute(IdeCommandId.ToolsOptions));
          dialogs.Verify(d => d.ShowOptionsAsync(), Times.Exactly(2));
        });

  [TestMethod]
  public async Task StatusBarSuppliesContextAndLeavesActivationToTheItemAsync() => await HeadlessTest.RunAsync(() =>
        {
          var context = new Mock<IIdeExtensionContext>();
          var item = new PanelButton();
          AddinHost.ConfigureStatusBarItem(item, AddinPath.IdeStatusBarLeft, context.Object);

          Assert.AreSame(item, item.ContextMenu!.PlacementTarget);
          Assert.AreEqual(PlacementMode.TopEdgeAlignedLeft, item.ContextMenu.Placement);

          context.VerifyNoOtherCalls();
          item.Activate();
          context.Verify(c => c.ShowTextPanel("Test.Output", "Output"), Times.Once);
          Assert.IsFalse(item.ContextMenu.IsOpen);

          var plain = new Button();
          AddinHost.ConfigureStatusBarItem(plain, AddinPath.IdeStatusBarRight, null);
          Assert.IsNull(plain.ContextMenu);
        });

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
        DockTabBehavior.Register();
        window = new Views.MainWindow { Addins = host };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();

        // Test docked add-in discovery on bottom right of IDE view.
        var right = window.FindControl<StackPanel>("StatusBarRight")!;
        Assert.AreEqual(useAddin, right.Children.OfType<Pomodoro.PomodoroView>().Any());

        // Test the welcome page menu item and its contents,
        var menu = window.FindControl<MenuItem>("WelcomePageMenuItem")!;
        Assert.AreEqual(useAddin, window.GetVisualDescendants().OfType<WelcomePageView>().Any());

        if (useAddin)
          Assert.IsEmpty(shell.Documents);

        menu.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();

        var view = window.GetVisualDescendants().OfType<WelcomePageView>().Single();
        Assert.Contains(block => block.Text == heading, view.GetVisualDescendants().OfType<TextBlock>());
        Assert.Contains(block => block.Text == "No news is good news...", view.GetVisualDescendants().OfType<TextBlock>());

        var newsSettings = view.FindControl<Button>("NewsSettingsButton")!;
        Assert.AreEqual(useAddin, newsSettings.IsEnabled);

        if (useAddin)
        {
          var flyout = (MenuFlyout)newsSettings.Flyout!;
          flyout.ShowAt(newsSettings);
          Dispatcher.UIThread.RunJobs();
          var options = flyout.Items.OfType<MenuItem>().Single();

          Assert.AreEqual("Options...", options.Header);
          Assert.AreSame(shell.Commands.Find(IdeCommandId.ToolsOptions), options.Command);
          Assert.AreEqual("welcome-page", options.CommandParameter);

          options.Command!.Execute(options.CommandParameter);
          flyout.Hide();
          dialogs.Verify(d => d.ShowOptionsAsync("welcome-page"), Times.Once);
        }

        Assert.Contains(block => block.Text == "Coming soon...", view.GetVisualDescendants().OfType<TextBlock>());
        Assert.IsNull(shell.ActiveDocument);
        Assert.IsTrue(shell.CmdCloseDocument.CanExecute());
        Assert.IsFalse(shell.CmdSave.CanExecute());

        await RunCommandAsync(() => view.FindControl<Button>("NewProjectButton")!.Command!.Execute(null));
        dialogs.Verify(d => d.ShowNewProjectAsync(), Times.Once);
        Assert.AreEqual(solutionPath, shell.SolutionExplorer.Roots[0].Path);

        async Task<WelcomePageView> CloseAndReturnToWelcomeAsync()
        {
          Dispatcher.UIThread.RunJobs();
          window.UpdateLayout();
          Assert.IsEmpty(window.GetVisualDescendants().OfType<WelcomePageView>());
          Assert.IsTrue(shell.CmdCloseSolution.CanExecute());

          await RunCommandAsync(shell.CmdCloseSolution.Execute);
          Dispatcher.UIThread.RunJobs();
          window.UpdateLayout();
          return window.GetVisualDescendants().OfType<WelcomePageView>().Single();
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
          var button = view.GetVisualDescendants()
                           .OfType<Button>()
                           .Single(control => control.CommandParameter is RecentWorkspace item && item.Path == path);

          Assert.IsInstanceOfType<AsyncDelegateCommand<RecentWorkspace>>(button.Command);
          Assert.Contains(icon => icon.Data is not null && icon.Stroke is not null && icon.StrokeThickness == 1.5,
            button.GetVisualDescendants().OfType<Avalonia.Controls.Shapes.Path>());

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
        Assert.IsEmpty(window.GetVisualDescendants().OfType<WelcomePageView>());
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

  /// <summary>Checks that the host discovers the sample provider through the SDK interface's full type name.</summary>
  [TestMethod]
  public void WelcomePageProviderUsesSdkTypePath()
  {
    using var fixture = new TemporaryDirectory();
    var packages = Directory.CreateDirectory(Path.Combine(fixture.Path, "packages"));
    var path = $"/Zero/Ide/TypeExtensions/{typeof(IWelcomePageProvider).FullName}";
    Assert.AreEqual(AddinPath.IdeWelcomePageProviders, path);
    File.WriteAllText(Path.Combine(packages.FullName, "Welcome.addin.xml"), $"""
      <Addin id="Zero.Ide.Tests.Welcome" version="1.0">
        <Dependencies>
          <Addin id="Zero.Ide" version="1.0" />
          <Addin id="Zero.Ide.Addins.Sample" version="1.0" />
        </Dependencies>
        <Extension path="{path}">
          <Type id="Example.Welcome" class="Zero.Ide.Addins.Sample.WelcomePageProvider" />
        </Extension>
      </Addin>
      """);

    using var host = new AddinHost();
    host.Discover(Path.Combine(fixture.Path, "registry"), AppContext.BaseDirectory, packages.FullName);
    Assert.AreEqual("Welcome Page overridden with the Sample Add-in", host.CreateWelcomePage()?.Heading);
  }

  private sealed class OptionsButton : Button, IIdeContextAware
  {
    public void Activate() => OnClick();

    public void Initialize(IIdeExtensionContext context) => Command = context.Commands.Find(IdeCommandId.ToolsOptions);
  }

  private sealed class PanelButton : Button, IIdeContextAware
  {
    public void Activate() => OnClick();

    public void Initialize(IIdeExtensionContext context)
    {
      ContextMenu = new ContextMenu();
      Click += (_, _) => context.ShowTextPanel("Test.Output", "Output");
    }
  }
}
