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
using Dock.Model.Core;
using Moq;
using Prism.Commands;
using Prism.Container.DryIoc;
using Prism.Ioc;
using Zero.Dbg;
using Zero.Ide.Addins;
using Zero.Ide.Docking;
using Zero.Ide.Extensibility;
using Zero.Ide.Highlighting;
using Zero.Ide.Models;
using Zero.Ide.Services;
using Zero.Ide.ViewModels;

namespace Zero.Ide.Tests;

[TestClass]
public class BuildTests
{
  [TestMethod]
  [DataRow(true)]
  [DataRow(false)]
  public async Task BuildAndRunDoesNotLaunchAfterFailureOrSaveCancellationAsync(bool cancelSave)
  {
    var file = CreateFile("sample.zasm");
    var compiler = new Mock<ICompilerService>();
    compiler.Setup(c => c.BuildAsync(
      compilerPath: It.IsAny<string>(),
      sourcePath: It.IsAny<string>(),
      configuration: It.IsAny<string>(),
      cleanFirst: false))
      .ReturnsAsync(new CompilerResult(2, "Assembly error", "sample.exe"));

    var runner = new Mock<IProgramRunner>();
    var shell = new MainWindowViewModel(
      CreateEditor(),
      CreateDialogs(cancelSave ? null : file.Object).Object,
      compilerService: compiler.Object, programRunner: runner.Object);

    await ExecuteAsync(shell, shell.CmdBuildAndRun);
    runner.Verify(r => r.Run(It.IsAny<string>(), It.IsAny<string>()), Times.Never);
    Assert.AreEqual(cancelSave ? "Idle" : "Build failure", shell.BuildStatus);
  }

  [TestMethod]
  public async Task BuildAndRunLaunchesOnlyAfterSuccessfulCompilationAsync()
  {
    var file = CreateFile("sample.zasm");
    var compiler = new Mock<ICompilerService>(MockBehavior.Strict);
    var runner = new Mock<IProgramRunner>(MockBehavior.Strict);
    var sequence = new MockSequence();

    compiler.InSequence(sequence)
      .Setup(c => c.BuildAsync("compiler", file.Object.Path.LocalPath, "Debug", false))
      .ReturnsAsync(new CompilerResult(0, "Compiled sample", "sample.exe"));

    runner.InSequence(sequence).Setup(r => r.Run("sample.exe", Path.GetDirectoryName(file.Object.Path.LocalPath)!));
    var shell = new MainWindowViewModel(CreateEditor(), CreateDialogs(file.Object).Object,
      compilerService: compiler.Object, programRunner: runner.Object);

    await ExecuteAsync(shell, shell.CmdBuildAndRun);
    runner.Verify(r => r.Run("sample.exe", It.IsAny<string>()), Times.Once);
    Assert.AreEqual("Idle", shell.BuildStatus);
    Assert.IsFalse(shell.IsBusy);
    Assert.Contains("Started", shell.Status);
  }

  [TestMethod]
  public async Task BuildSavesCurrentTextAndTransitionsFromBuildingToIdleAsync()
  {
    var editor = CreateEditor();
    editor.Text = "ret \t";

    var file = CreateFile("sample.ZASM");
    var dialogs = CreateDialogs(file.Object);
    var compiler = new Mock<ICompilerService>();
    var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
    var result = new TaskCompletionSource<CompilerResult>(TaskCreationOptions.RunContinuationsAsynchronously);

    compiler.Setup(c => c.BuildAsync("compiler", file.Object.Path.LocalPath, "Release", true))
      .Callback(() => started.TrySetResult()).Returns(result.Task);

    var shell = new MainWindowViewModel(editor, dialogs.Object, compilerService: compiler.Object)
    {
      BuildConfiguration = "Release",
    };

    var finished = ExecuteAsync(shell, shell.CmdRebuild);
    await started.Task.WaitAsync(TimeSpan.FromSeconds(5));

    Assert.AreEqual("ret", editor.Text);
    Assert.IsFalse(editor.IsModified);
    Assert.IsTrue(shell.IsBuilding);
    Assert.AreEqual("Building...", shell.BuildStatus);
    Assert.IsFalse(shell.CmdBuild.CanExecute());
    Assert.IsFalse(shell.CmdSave.CanExecute());
    Assert.IsFalse(await shell.CanCloseAsync());

    shell.CmdBuild.Execute(); // A programmatic re-entry must not start another process.
    result.SetResult(new CompilerResult(0, "Compiled sample", "sample.exe"));
    await finished;

    Assert.AreEqual("Idle", shell.BuildStatus);
    Assert.IsFalse(shell.IsBusy);
    Assert.IsTrue(shell.CmdRebuild.CanExecute());
    Assert.Contains("Build succeeded", shell.Status);
    Assert.Contains("Compiled sample", shell.BuildOutput);

    compiler.Verify(c => c.BuildAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<bool>()), Times.Once);
  }

  [TestMethod]
  public async Task CancellingSavePreventsCompilationAsync()
  {
    var dialogs = CreateDialogs(null);
    var compiler = new Mock<ICompilerService>();
    var shell = new MainWindowViewModel(CreateEditor(), dialogs.Object, compilerService: compiler.Object);
    await ExecuteAsync(shell, shell.CmdBuild);

    Assert.AreEqual("Idle", shell.BuildStatus);
    Assert.IsFalse(shell.IsBusy);
    compiler.Verify(c => c.BuildAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<bool>()), Times.Never);
  }

  [TestMethod]
  public void CleanOnlyRemovesSelectedSourceAndConfigurationArtifact()
  {
    var root = Path.Combine(Path.GetTempPath(), "Zero.Ide.Build.Tests", Guid.NewGuid().ToString("N"));
    Directory.CreateDirectory(root);

    try
    {
      var source = Path.Combine(root, "sample.zasm");
      File.WriteAllText(source, "ret");

      var debug = Path.Combine(root, ".zeroide", "Debug", "sample.zasm", "sample.exe");
      var release = Path.Combine(root, ".zeroide", "Release", "sample.zasm", "sample.exe");

      Directory.CreateDirectory(Path.GetDirectoryName(debug)!);
      Directory.CreateDirectory(Path.GetDirectoryName(release)!);
      File.WriteAllText(debug, "debug");
      File.WriteAllText(release, "release");
      File.WriteAllText(debug + DebugMap.Extension, "debug map");
      File.WriteAllText(release + DebugMap.Extension, "release map");

      var linuxDebug = Path.Combine(Path.GetDirectoryName(debug)!, "sample");
      var legacyDebug = Path.Combine(Path.GetDirectoryName(debug)!, "sample.bin");

      File.WriteAllText(linuxDebug, "linux");
      File.WriteAllText(legacyDebug, "legacy");

      using var addins = new AddinHost();
      addins.Discover(Path.Combine(root, "registry"), AppContext.BaseDirectory, Path.Combine(root, "addins"));
      var service = new CompilerService(addins);
      service.Clean(source, "Debug");
      service.Clean(source, "Debug"); // A repeated clean is harmless.

      Assert.IsFalse(File.Exists(debug));
      Assert.IsFalse(File.Exists(debug + DebugMap.Extension));
      Assert.IsFalse(File.Exists(linuxDebug));
      Assert.IsFalse(File.Exists(legacyDebug));
      Assert.IsTrue(File.Exists(release));
      Assert.IsTrue(File.Exists(release + DebugMap.Extension));
      Assert.AreEqual("ret", File.ReadAllText(source));
      Assert.ThrowsExactly<ArgumentException>(() => service.Clean(source, "../../"));
    }
    finally
    {
      var fixtureRoot = Path.GetFullPath(Path.Combine(Path.GetTempPath(), "Zero.Ide.Build.Tests")) + Path.DirectorySeparatorChar;
      Assert.IsTrue(Path.GetFullPath(root).StartsWith(fixtureRoot, StringComparison.OrdinalIgnoreCase));
      Directory.Delete(root, true);
    }
  }

  [TestMethod]
  public async Task CompilerLaunchExceptionBecomesBuildFailureAsync()
  {
    var file = CreateFile("sample.zasm");
    var dialogs = CreateDialogs(file.Object);
    var compiler = new Mock<ICompilerService>();

    compiler
      .Setup(c => c.BuildAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(), false))
      .ThrowsAsync(new IOException("Compiler could not start"));

    var shell = new MainWindowViewModel(CreateEditor(), dialogs.Object, compilerService: compiler.Object);
    await ExecuteAsync(shell, shell.CmdBuild);
    Assert.AreEqual("Build failure", shell.BuildStatus);
    Assert.IsFalse(shell.IsBuilding);
    Assert.IsFalse(shell.IsBusy);
    Assert.Contains("could not start", shell.BuildOutput);
  }

  [TestMethod]
  public void ContainerInjectsCompilerServiceIntoBuildCommands()
  {
    var container = new DryIocContainerExtension();
    container.RegisterInstance<ICompilerService>(Mock.Of<ICompilerService>());
    container.RegisterInstance<IProgramRunner>(Mock.Of<IProgramRunner>());
    container.RegisterInstance<IEditorDialogService>(Mock.Of<IEditorDialogService>());
    container.RegisterInstance<ISettingsService>(Mock.Of<ISettingsService>(s => s.Ide == IdeSettings.Default));
    container.RegisterSingleton<EditorViewModel>();
    container.RegisterSingleton<MainWindowViewModel>();
    var shell = container.Resolve<MainWindowViewModel>();

    Assert.IsTrue(shell.CmdBuild.CanExecute());
    Assert.IsTrue(shell.CmdRebuild.CanExecute());
    Assert.IsTrue(shell.CmdClean.CanExecute());
    Assert.IsTrue(shell.CmdBuildAndRun.CanExecute());
  }

  [TestMethod]
  [DataRow(false)]
  [DataRow(true)]
  public async Task F5BuildsAndRunsTheStartupProjectAsync(bool standalone) => await HeadlessTest.RunAsync(async () =>
  {
    var root = Directory.CreateTempSubdirectory("Zero.Ide.Build.Tests-");
    try
    {
      var project = root.CreateSubdirectory("src/App");
      var solutionPath = Path.Combine(root.FullName, "example.zero");
      var projectPath = Path.Combine(project.FullName, "App.ZPROJ");
      var entryPath = Path.Combine(project.FullName, "main.zasm");
      var include = Path.Combine(project.FullName, "include space");
      var shared = Path.Combine(root.FullName, "shared");

      File.WriteAllText(projectPath, """
<Project Version="1">
<Entry Path="main.zasm" Point="start" />
<IncludeDirectory Path="include space" />
<IncludeDirectory Path="../../shared" />
</Project>
""");
      File.WriteAllText(solutionPath, """
<Solution>
<Project Path="Other.csproj" />
<Folder Name="/Source/">
  <File Path="README.md" />
  <Project Path="src/App/App.ZPROJ" />
</Folder>
</Solution>
""");

      var compiler = new Mock<ICompilerService>(MockBehavior.Strict);
      var runner = new Mock<IProgramRunner>(MockBehavior.Strict);
      var dialogs = CreateDialogs(null);
      var settings = Mock.Of<ISettingsService>(s => s.Ide == IdeSettings.Default);
      Mock.Get(settings).Setup(s => s.ReadAddinOptions("Compiler")).Returns(new Dictionary<string, string> { ["Path"] = "compiler" });
      var output = Path.Combine(project.FullName, "program.exe");

      compiler.Setup(c => c.BuildAsync("compiler", entryPath, "Debug", false,
        It.Is<ProjectBuildOptions>(options => options.EntryPoint == "start" &&
          options.IncludeDirectories.Count == 2 && options.IncludeDirectories[0] == include &&
          options.IncludeDirectories[1] == shared)))
        .ReturnsAsync(new CompilerResult(0, "Compiled startup project", output));

      runner.Setup(r => r.Run(output, project.FullName));

      using var shell = new MainWindowViewModel(CreateEditor(), dialogs.Object, settings,
        compilerService: compiler.Object, programRunner: runner.Object);

      await shell.OpenWorkspaceFileAsync(standalone ? projectPath : solutionPath);

      var node = shell.SolutionExplorer.Roots[0];
      if (!standalone)
      {
        Assert.AreEqual("Other.csproj", node.Children[0].Name);
        Assert.AreEqual("Source", node.Children[1].Name);
        Assert.AreEqual("README.md", node.Children[1].Children[0].Name);
        node = node.Children[1].Children[1];
      }

      Assert.AreEqual(projectPath, node.Path);
      Assert.AreEqual(entryPath, node.Children[0].Path);
      Assert.AreEqual(include, node.Children[1].Path);
      Assert.AreEqual(standalone ? project.FullName : root.FullName, shell.SolutionExplorer.WorkspacePath);
      Assert.IsTrue(shell.CmdStart.CanExecute());
      await ExecuteAsync(shell, shell.CmdStart);

      Assert.AreEqual("Idle", shell.BuildStatus, shell.BuildOutput);
      compiler.VerifyAll();
      runner.Verify(r => r.Run(output, project.FullName), Times.Once);
      dialogs.Verify(d => d.SaveFileAsync(It.IsAny<string>()), Times.Never);
    }
    finally
    {
      var tempRoot = Path.TrimEndingDirectorySeparator(Path.GetFullPath(Path.GetTempPath())) + Path.DirectorySeparatorChar;
      Assert.IsTrue(root.FullName.StartsWith(tempRoot, StringComparison.OrdinalIgnoreCase));
      root.Delete(recursive: true);
    }
  });

  [TestMethod]
  public async Task FailedBuildDisplaysDiagnosticsAndSuccessfulRetryClearsFailureAsync()
  {
    var file = CreateFile("sample.zasm");
    var dialogs = CreateDialogs(file.Object);
    var compiler = new Mock<ICompilerService>();

    compiler
      .SetupSequence(c => c.BuildAsync("compiler", file.Object.Path.LocalPath, "Debug", false))
      .ReturnsAsync(new CompilerResult(2, "Assembly error: unknown instruction", "sample.exe"))
      .ReturnsAsync(new CompilerResult(0, "Compiled sample", "sample.exe"));

    var shell = new MainWindowViewModel(CreateEditor(), dialogs.Object, compilerService: compiler.Object);
    await ExecuteAsync(shell, shell.CmdBuild);

    Assert.AreEqual("Build failure", shell.BuildStatus);
    Assert.IsTrue(shell.HasBuildFailed);
    Assert.IsFalse(shell.IsBuilding);

    dialogs.Verify(d => d.ShowMessageAsync("Build failure", It.Is<string>(s => s.Contains("unknown instruction"))), Times.Once);
    await ExecuteAsync(shell, shell.CmdBuildOutput);

    dialogs.Verify(d => d.ShowMessageAsync("Build output", It.Is<string>(s => s.Contains("unknown instruction"))), Times.Once);
    await ExecuteAsync(shell, shell.CmdBuild);

    Assert.AreEqual("Idle", shell.BuildStatus);
    Assert.IsFalse(shell.HasBuildFailed);

    dialogs.Verify(d => d.SaveFileAsync(It.IsAny<string>()), Times.Once);
    await ExecuteAsync(shell, shell.CmdClean);
    compiler.Verify(c => c.Clean(file.Object.Path.LocalPath, "Debug"), Times.Once);
  }

  [TestMethod]
  public async Task MissingCompilerExplainsHowToConfigureItAsync()
  {
    var compiler = new Mock<ICompilerService>();
    var dialogs = CreateDialogs(null);

    var shell = new MainWindowViewModel(new EditorViewModel(), dialogs.Object, compilerService: compiler.Object);
    await ExecuteAsync(shell, shell.CmdBuild);

    Assert.AreEqual("Build failure", shell.BuildStatus);
    Assert.Contains("Tools > Options > Compilers", shell.BuildOutput);

    dialogs.Verify(d => d.SaveFileAsync(It.IsAny<string>()), Times.Never);
  }

  [TestMethod]
  public async Task NsisStartupFileIsScopedToItsProjectAsync() => await HeadlessTest.RunAsync(async () =>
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
  [DoNotParallelize]
  public async Task NsisStartupRunsOnlyTheCompiledInstallerAsync() => await HeadlessTest.RunAsync(async () =>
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

      File.WriteAllText(project, """<Project><File Path="main script.nsi"/><Startup>other.nsi</Startup><File Path="common.nsh"/></Project>""");
      File.WriteAllText(Path.Combine(fixture.FullName, "other.nsi"), "!error Wrong script");
      File.WriteAllText(entry, "OutFile \"Custom Setup.exe\"\nRequestExecutionLevel user\nSection\nSectionEnd\n");

      var settings = Mock.Of<ISettingsService>(s => s.Ide == IdeSettings.Default);
      var path = Path.GetFullPath("../../../../tools/nsis/3.11/nsis-3.11", AppContext.BaseDirectory);

      Mock.Get(settings).Setup(s => s.ReadAddinOptions("NSIS")).Returns(new Dictionary<string, string> { ["Path"] = path });

      var runner = new Mock<IProgramRunner>(MockBehavior.Strict);
      runner.Setup(r => r.RunInstaller(output, fixture.FullName));
      var compiler = new Mock<ICompilerService>(MockBehavior.Strict);

      compiler.Setup(c => c.BuildAsync(path, entry, "Debug", false, It.IsAny<ProjectBuildOptions>()))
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
  public async Task RunFailurePreservesSuccessfulBuildDiagnosticsAndAllowsRetryAsync()
  {
    var file = CreateFile("sample.zasm");
    var compiler = new Mock<ICompilerService>();
    compiler.Setup(c => c.BuildAsync(
      It.IsAny<string>(),
      It.IsAny<string>(),
      It.IsAny<string>(),
      false))
      .ReturnsAsync(new CompilerResult(0, "Compiled sample", "sample.exe"));

    var runner = new Mock<IProgramRunner>();
    runner.Setup(r => r.Run(It.IsAny<string>(), It.IsAny<string>())).Throws(new InvalidOperationException("Incompatible host"));
    var dialogs = CreateDialogs(file.Object);
    var shell = new MainWindowViewModel(CreateEditor(), dialogs.Object, compilerService: compiler.Object, programRunner: runner.Object);

    await ExecuteAsync(shell, shell.CmdBuildAndRun);

    Assert.AreEqual("Run failure", shell.BuildStatus);
    Assert.IsTrue(shell.HasRunFailed);
    Assert.IsFalse(shell.HasBuildFailed);
    Assert.IsFalse(shell.IsBusy);
    Assert.Contains("Compiled sample", shell.BuildOutput);
    Assert.Contains("Incompatible host", shell.BuildOutput);

    dialogs.Verify(d => d.ShowMessageAsync("Run failure", "Incompatible host"), Times.Once);
    await ExecuteAsync(shell, shell.CmdBuild);

    Assert.AreEqual("Idle", shell.BuildStatus);
    Assert.IsFalse(shell.HasRunFailed);
    runner.Verify(r => r.Run(It.IsAny<string>(), It.IsAny<string>()), Times.Once);
  }

  [TestMethod]
  public async Task SaveFailurePreventsCompilerInvocationAsync()
  {
    var file = CreateFile("sample.zasm");
    file.Setup(f => f.OpenWriteAsync()).ThrowsAsync(new IOException("Disk full"));

    var compiler = new Mock<ICompilerService>();
    var editor = CreateEditor();
    editor.Text = "ret";

    var shell = new MainWindowViewModel(editor, CreateDialogs(file.Object).Object, compilerService: compiler.Object);
    await ExecuteAsync(shell, shell.CmdBuild);

    Assert.AreEqual("Build failure", shell.BuildStatus);
    Assert.IsTrue(editor.IsModified);
    Assert.Contains("Disk full", shell.BuildOutput);

    compiler.Verify(c => c.BuildAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<bool>()), Times.Never);
  }

  /// <summary>Verifies folder export, startup persistence, solution copies, closing, and the reopened solution's F5 target.</summary>
  [TestMethod]
  public async Task SolutionCommandsSaveAndRestoreTheStartupProjectAsync() => await HeadlessTest.RunAsync(async () =>
  {
    var fixture = Directory.CreateTempSubdirectory("Zero.Ide.Build.Tests-");
    try
    {
      var folder = fixture.CreateSubdirectory("workspace").FullName;
      var first = Directory.CreateDirectory(Path.Combine(folder, "first")).FullName;
      var second = Directory.CreateDirectory(Path.Combine(folder, "second")).FullName;

      File.WriteAllText(Path.Combine(first, "First.zproj"), """<Project><Entry Path="first.zasm" /></Project>""");

      var secondProject = Path.Combine(second, "Second.zproj");
      File.WriteAllText(secondProject, """<Project><Entry Path="main.zasm" Point="start" /><IncludeDirectory Path="../headers" /></Project>""");

      var entry = Path.Combine(second, "main.zasm");
      File.WriteAllText(entry, "start: ret");
      File.WriteAllText(Path.Combine(folder, "loose.zasm"), "ret");

      var solution = Path.Combine(folder, "Workspace.zero");
      var copyFolder = fixture.CreateSubdirectory("copies").FullName;
      var copy = Path.Combine(copyFolder, "Copy.zero");
      var dialogs = CreateDialogs(null);

      dialogs.Setup(d => d.OpenFolderAsync()).ReturnsAsync(folder);
      dialogs.Setup(d => d.SaveSolutionFileAsync("workspace.zero", folder)).ReturnsAsync(CreateFile(solution).Object);
      dialogs.Setup(d => d.SaveSolutionFileAsync("Workspace.zero", folder)).ReturnsAsync(CreateFile(copy).Object);

      var settings = Mock.Of<ISettingsService>(s => s.Ide == IdeSettings.Default);
      Mock.Get(settings).Setup(s => s.ReadAddinOptions("Compiler")).Returns(new Dictionary<string, string> { ["Path"] = "compiler" });

      var compiler = new Mock<ICompilerService>(MockBehavior.Strict);
      var runner = new Mock<IProgramRunner>(MockBehavior.Strict);
      var output = Path.Combine(second, "program.exe");

      compiler.Setup(
        c => c.BuildAsync(
          "compiler",
          entry,
          "Debug",
          false,
          It.Is<ProjectBuildOptions>(options => options.EntryPoint == "start" &&
          options.IncludeDirectories.Count == 1 && options.IncludeDirectories[0] == Path.Combine(folder, "headers"))))
      .ReturnsAsync(new CompilerResult(0, "Compiled startup project", output));

      runner.Setup(r => r.Run(output, second));

      using var shell = new MainWindowViewModel(CreateEditor(), dialogs.Object, settings,
        compilerService: compiler.Object, programRunner: runner.Object);
      var explorer = shell.SolutionExplorer;

      Assert.IsFalse(shell.CmdSaveFolderAsSolution.CanExecute());

      await ExecuteAsync(shell, shell.CmdOpenFolder);
      Assert.IsTrue(shell.CmdSaveFolderAsSolution.CanExecute());

      await ExecuteAsync(shell, shell.CmdSaveFolderAsSolution);
      Assert.IsFalse(shell.CmdSaveFolderAsSolution.CanExecute());

      var root = explorer.Roots[0];
      Assert.AreEqual(solution, root.Path);
      Assert.IsTrue(root.Children[0].IsStartupProject);
      Assert.AreEqual("loose.zasm", root.Children[2].Name);

      explorer.SelectedNode = root.Children[1];
      Assert.AreEqual("Save Second.zproj", explorer.SaveManifestHeader);
      Assert.IsTrue(shell.CmdCloseSolution.CanExecute());
      Assert.AreEqual("Close Solution", explorer.CloseManifestHeader);
      Assert.IsTrue(explorer.CanSetStartupProject);

      await explorer.CmdSetStartupProject.Execute(root.Children[1], null);
      Assert.IsFalse(root.Children[0].IsStartupProject);
      Assert.IsTrue(root.Children[1].IsStartupProject);
      Assert.AreEqual("start: ret", shell.Editor.ReadProjectEntryText?.Invoke());
      Assert.AreEqual("second/Second.zproj", (string?)XDocument.Load(solution).Root!.Attribute("StartupProject"));
      await ExecuteAsync(shell, shell.CmdSaveSelectedManifest);
      Assert.AreEqual("Saved Second.zproj", shell.Status);

      explorer.SelectedNode = root;
      Assert.IsTrue(shell.CmdCloseSolution.CanExecute());
      Assert.AreEqual("Save Workspace.zero as...", explorer.SaveSolutionAsHeader);

      await ExecuteAsync(shell, shell.CmdSaveSelectedManifest);
      await ExecuteAsync(shell, shell.CmdSaveSolutionAs);
      Assert.AreEqual(copy, explorer.Roots[0].Path, shell.Status);
      Assert.AreEqual("../workspace/second/Second.zproj", (string?)XDocument.Load(copy).Root!.Attribute("StartupProject"));
      Assert.AreEqual("second/Second.zproj", (string?)XDocument.Load(solution).Root!.Attribute("StartupProject"));

      await ExecuteAsync(shell, shell.CmdCloseSolution);
      Assert.IsEmpty(explorer.Roots);
      Assert.IsNull(shell.ProjectRunGesture);

      await shell.OpenWorkspaceFileAsync(copy);
      Assert.IsTrue(explorer.Roots[0].Children[1].IsStartupProject);
      Assert.IsTrue(shell.CmdStart.CanExecute());

      await ExecuteAsync(shell, shell.CmdStart);
      Assert.AreEqual("Idle", shell.BuildStatus, shell.BuildOutput);

      compiler.VerifyAll();
      runner.Verify(r => r.Run(output, second), Times.Once);
    }
    finally
    {
      var tempRoot = Path.TrimEndingDirectorySeparator(Path.GetFullPath(Path.GetTempPath())) + Path.DirectorySeparatorChar;
      Assert.IsTrue(fixture.FullName.StartsWith(tempRoot, StringComparison.OrdinalIgnoreCase));
      fixture.Delete(recursive: true);
    }
  });

  [TestMethod]
  public async Task UnregisteredSourceIsRejectedBeforeCompilerInvocationAsync()
  {
    var file = CreateFile("sample.txt");
    var compiler = new Mock<ICompilerService>();
    var shell = new MainWindowViewModel(CreateEditor(), CreateDialogs(file.Object).Object, compilerService: compiler.Object);

    await ExecuteAsync(shell, shell.CmdBuild);

    Assert.AreEqual("Build failure", shell.BuildStatus);
    Assert.Contains("No compiler is registered for '.txt'", shell.BuildOutput);
    compiler.Verify(c => c.BuildAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<bool>()), Times.Never);
  }

  /// <summary>Checks that opening and closing a workspace toggles only the Welcome Page.</summary>
  /// <param name="fileName">Manifest to open after testing a failed load.</param>
  /// <param name="header">Expected close command for the selected root.</param>
  [TestMethod]
  [DataRow("Example.zproj", "Close Project")]
  [DataRow("Example.zero", "Close Solution")]
  public async Task WelcomePageFollowsWorkspaceAsync(string fileName, string header) => await HeadlessTest.RunAsync(async () =>
  {
    var fixture = Directory.CreateTempSubdirectory("Zero.Ide.Welcome-");
    try
    {
      using var shell = new MainWindowViewModel(CreateEditor(), CreateDialogs(null).Object);
      var editor = shell.Documents.Single();
      var dock = (IDock)editor.Owner!;
      void ShowWelcome() => shell.DockFactory.ShowWelcomePage(() => new IdeWelcomePage("Welcome", ""), () => null);
      shell.WelcomePageRequested += ShowWelcome;
      ShowWelcome();

      if (fileName == "Example.zero")
        editor.Editor.Text = "unsaved changes";
      else
        shell.RemoveStartupPlaceholder();

      var welcome = dock.VisibleDockables!.OfType<WelcomePageDocument>().Single();
      var path = Path.Combine(fixture.FullName, fileName);
      await shell.OpenWorkspaceFileAsync(path);

      Assert.AreSame(welcome, dock.ActiveDockable);

      File.WriteAllText(Path.Combine(fixture.FullName, "Example.zproj"), """<Project><Entry Path="main.zasm" /></Project>""");
      File.WriteAllText(Path.Combine(fixture.FullName, "Example.zero"), """<Solution><Project Path="Example.zproj" /></Solution>""");
      await shell.OpenWorkspaceFileAsync(path);

      Assert.IsEmpty(dock.VisibleDockables!.OfType<WelcomePageDocument>());

      if (fileName == "Example.zero")
      {
        Assert.AreSame(editor, shell.Documents.Single());
        Assert.IsTrue(editor.IsModified);
      }
      else
      {
        Assert.IsFalse(shell.HasClosableDocument);
      }

      var explorer = shell.SolutionExplorer;
      explorer.SelectedNode = null;
      Assert.AreEqual(header, explorer.CloseManifestHeader);
      Assert.IsTrue(shell.CmdCloseSolution.CanExecute());

      var root = explorer.Roots.Single();
      var project = root.IsSolution ? root.Children.Single() : root;
      explorer.SelectedNode = project.Children.Single();
      Assert.AreEqual(header, explorer.CloseManifestHeader);
      Assert.IsTrue(shell.CmdCloseSolution.CanExecute());

      await ExecuteAsync(shell, shell.CmdCloseSolution);
      Assert.IsFalse(shell.CmdCloseSolution.CanExecute());
      Assert.AreSame(dock.VisibleDockables!.OfType<WelcomePageDocument>().Single(), dock.ActiveDockable);

      await shell.OpenWorkspaceFileAsync(path);
      ShowWelcome();

      await ExecuteAsync(shell, shell.CmdCloseSolution);
      Assert.AreSame(dock.VisibleDockables!.OfType<WelcomePageDocument>().Single(), dock.ActiveDockable);
    }
    finally
    {
      fixture.Delete(true);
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

  private static Mock<IStorageFile> CreateFile(string name)
  {
    var file = new Mock<IStorageFile>();
    file.SetupGet(f => f.Name).Returns(name);
    file.SetupGet(f => f.Path).Returns(new Uri(Path.Combine(Path.GetTempPath(), name)));
    file.Setup(f => f.OpenWriteAsync()).ReturnsAsync(() => new MemoryStream());
    return file;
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
