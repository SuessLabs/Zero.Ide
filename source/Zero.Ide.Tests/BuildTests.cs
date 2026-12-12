// Copyright Xeno Innovations, Inc. 2026
// See the LICENSE file in the project root for more information.

using System;
using System.IO;
using System.Threading.Tasks;
using System.Xml.Linq;
using Avalonia.Platform.Storage;
using Moq;
using Prism.Commands;
using Prism.Container.DryIoc;
using Prism.Ioc;
using Zero.Dbg;
using Zero.Ide.Addins;
using Zero.Ide.Extensibility;
using Zero.Ide.Models;
using Zero.Ide.Services;
using Zero.Ide.ViewModels;

namespace Zero.Ide.Tests;

[TestClass]
public class BuildTests
{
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
      var current = IdeSettings.Default with { CompilerPath = "compiler" };
      var settings = Mock.Of<ISettingsService>(s => s.Current == current);
      var compiler = new Mock<ICompilerService>(MockBehavior.Strict);
      var runner = new Mock<IProgramRunner>(MockBehavior.Strict);
      var output = Path.Combine(second, "program.exe");
      compiler.Setup(c => c.BuildAsync("compiler", entry, "Debug", false,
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
      Assert.IsFalse(shell.CmdCloseSolution.CanExecute());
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
    container.RegisterInstance<ISettingsService>(Mock.Of<ISettingsService>(s => s.Current == IdeSettings.Default));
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
            var current = IdeSettings.Default with { CompilerPath = "compiler" };
            var settings = Mock.Of<ISettingsService>(s => s.Current == current);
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
    Assert.Contains("Tools > Options > Compiler", shell.BuildOutput);

    dialogs.Verify(d => d.SaveFileAsync(It.IsAny<string>()), Times.Never);
  }

  [TestMethod]
  public async Task NonZasmFileIsRejectedBeforeCompilerInvocationAsync()
  {
    var file = CreateFile("sample.txt");
    var compiler = new Mock<ICompilerService>();
    var shell = new MainWindowViewModel(CreateEditor(), CreateDialogs(file.Object).Object, compilerService: compiler.Object);

    await ExecuteAsync(shell, shell.CmdBuild);

    Assert.AreEqual("Build failure", shell.BuildStatus);
    Assert.Contains("Only .zasm", shell.BuildOutput);
    compiler.Verify(c => c.BuildAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<bool>()), Times.Never);
  }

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
      .SetupGet(s => s.Current)
      .Returns(IdeSettings.Default with { CompilerPath = "compiler", TrimTrailingWhitespaceOnSave = true });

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
      if (e.PropertyName == nameof(shell.IsBusy) && !shell.IsBusy) completed.TrySetResult();
    };

    command.Execute();
    await completed.Task.WaitAsync(TimeSpan.FromSeconds(5));
  }
}
