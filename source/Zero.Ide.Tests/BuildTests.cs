// Copyright Xeno Innovations, Inc. 2026
// See the LICENSE file in the project root for more information.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Xml.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Dock.Avalonia.Controls;
using Dock.Model.Core;
using Moq;
using Prism.Commands;
using Prism.Container.DryIoc;
using Prism.Ioc;
using Zero.Dbg;
using Zero.Ide.Addins;
using Zero.Ide.Core.Models;
using Zero.Ide.Core.Services;
using Zero.Ide.Docking;
using Zero.Ide.Extensibility.Build;
using Zero.Ide.Extensibility.Welcome;
using Zero.Ide.Services.Build;
using Zero.Ide.Services.Dialogs;
using Zero.Ide.Services.Events;
using Zero.Ide.Services.Execution;
using Zero.Ide.Tests.Helpers;
using Zero.Ide.ViewModels;
using Zero.Ide.ViewModels.Editor;

namespace Zero.Ide.Tests;

[TestClass]
public class BuildTests
{
  public TestContext TestContext { get; set; }

  [TestMethod]
  [DataRow(true)]
  [DataRow(false)]
  public async Task BuildAndRunDoesNotLaunchAfterFailureOrSaveCancellationAsync(bool cancelSave) =>
    await HeadlessTest.RunAsync(async () =>
    {
      using var fixture = new TemporaryDirectory();
      var file = LocalTestFile.Create(Path.Combine(fixture.Path, "sample.zasm"));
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
    });

  [TestMethod]
  public async Task BuildAndRunLaunchesOnlyAfterSuccessfulCompilationAsync() =>
    await HeadlessTest.RunAsync(async () =>
    {
      using var fixture = new TemporaryDirectory();
      var file = LocalTestFile.Create(Path.Combine(fixture.Path, "sample.zasm"));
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
    });

  [TestMethod]
  public async Task BuildSavesCurrentTextAndTransitionsFromBuildingToIdleAsync() =>
    await HeadlessTest.RunAsync(async () =>
    {
      var editor = CreateEditor();
      editor.Text = "ret \t";

      using var fixture = new TemporaryDirectory();
      var file = LocalTestFile.Create(Path.Combine(fixture.Path, "sample.ZASM"));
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
    });

  /// <summary>Checks that cancellation takes the state machine's canceled exit without launching a late result.</summary>
  [TestMethod]
  public async Task CancelBuildPreventsLaunchAsync() =>
    await HeadlessTest.RunAsync(async () =>
    {
      using var fixture = new TemporaryDirectory();
      var file = LocalTestFile.Create(Path.Combine(fixture.Path, "sample.zasm"));
      var pending = new TaskCompletionSource<CompilerResult>(TaskCreationOptions.RunContinuationsAsynchronously);
      var compiler = new Mock<ICompilerService>();
      compiler.Setup(c => c.BuildAsync("compiler", file.Object.Path.LocalPath, "Debug", false)).Returns(pending.Task);
      var runner = new Mock<IProgramRunner>(MockBehavior.Strict);
      using var shell = new MainWindowViewModel(CreateEditor(), CreateDialogs(file.Object).Object,
        compilerService: compiler.Object, programRunner: runner.Object);
      var build = ExecuteAsync(shell, shell.CmdBuildAndRun);
      for (var i = 0; i < 100 && !shell.CmdCancelBuild.CanExecute(); i++)
        await Task.Delay(10);

      Assert.IsTrue(shell.CmdCancelBuild.CanExecute());
      shell.CmdCancelBuild.Execute();
      pending.SetResult(new CompilerResult(0, "Compiled", "sample.exe"));
      await build;
      Assert.AreEqual("Idle", shell.BuildStatus);
      Assert.Contains("Build canceled", shell.BuildOutput);
      Assert.IsFalse(shell.CmdCancelBuild.CanExecute());
      runner.VerifyNoOtherCalls();
    });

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

      var debug = Path.Combine(root, "bin", "Debug", "sample.exe");
      var release = Path.Combine(root, "bin", "Release", "sample.exe");
      var sibling = Path.Combine(root, "bin", "Debug", "other.exe");

      Directory.CreateDirectory(Path.GetDirectoryName(debug)!);
      Directory.CreateDirectory(Path.GetDirectoryName(release)!);
      File.WriteAllText(debug, "debug");
      File.WriteAllText(sibling, "other");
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
      Assert.AreEqual("other", File.ReadAllText(sibling));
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
  public void CleanUsesConfigurationDirectoryForProjectsWithLegacyOutputFolder()
  {
    using var fixture = new TemporaryDirectory();
    var projectPath = Path.Combine(fixture.Path, "Sample.zproj");
    File.WriteAllText(Path.Combine(fixture.Path, "sample.zasm"), "ret");
    File.WriteAllText(projectPath, """
      <Project>
        <Entry Path="sample.zasm" />
        <Configuration Name="Profile" OutputName="Demo" OutputFolder="tools" />
      </Project>
      """);

    var output = Directory.CreateDirectory(Path.Combine(fixture.Path, "bin", "Profile")).FullName;
    var artifact = Path.Combine(output, "Demo.exe");
    var legacyOutput = Directory.CreateDirectory(Path.Combine(output, "tools")).FullName;
    var legacyArtifact = Path.Combine(legacyOutput, "Demo.exe");
    File.WriteAllText(artifact, "current");
    File.WriteAllText(legacyArtifact, "legacy");

    using var addins = new AddinHost();
    addins.Discover(Path.Combine(fixture.Path, "registry"), AppContext.BaseDirectory, Path.Combine(fixture.Path, "addins"));
    var project = addins.Workspaces.Load(projectPath).StartupProject!;
    new CompilerService(addins).Clean(project.EntryPath, "Profile", project.Configurations["Profile"]);

    Assert.IsFalse(File.Exists(artifact));
    Assert.IsTrue(File.Exists(legacyArtifact));
  }

  [TestMethod]
  public async Task CompilerLaunchExceptionBecomesBuildFailureAsync() =>
    await HeadlessTest.RunAsync(async () =>
    {
      using var fixture = new TemporaryDirectory();
      var file = LocalTestFile.Create(Path.Combine(fixture.Path, "sample.zasm"));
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
    });

  /// <summary>Builds a Windows executable directly inside each configuration directory.</summary>
  [TestMethod]
  public async Task CompilerPublishesDirectlyToConfigurationAsync()
  {
    var root = Path.GetFullPath("../../../../", AppContext.BaseDirectory);
    var compiler = Path.Combine(root, "libs/Zero.Language/output/Zero.Cli/Release/win-x64/native/zero.exe");
    if (!OperatingSystem.IsWindows() || !File.Exists(compiler))
      Assert.Inconclusive("Local Zero compiler unavailable.");

    using var fixture = new TemporaryDirectory();
    using var host = new AddinHost();
    host.Discover(Path.Combine(fixture.Path, "registry"), AppContext.BaseDirectory, Path.Combine(fixture.Path, "addins"));
    var service = new CompilerService(host);
    var source = Path.Combine(fixture.Path, "main.zasm");
    await File.WriteAllTextAsync(source, "ret");

    foreach (var configuration in new[] { "Debug", "Release" })
    {
      var result = await service.BuildAsync(compiler, source, configuration, false);
      var folder = Path.Combine(fixture.Path, "bin", configuration);
      Assert.IsTrue(result.Succeeded, result.Output);
      Assert.AreEqual(Path.Combine(folder, "main.exe"), result.OutputPath);
      Assert.IsTrue(File.Exists(result.OutputPath));
      Assert.IsFalse(Directory.Exists(Path.Combine(folder, "main.zasm")));
    }
  }

  /// <summary>Exercises installed command-line compilers against an erroneous include when available.</summary>
  /// <param name="nsis">Whether to exercise MakeNSIS instead of Zero CLI.</param>
  [TestMethod]
  [DataRow(false)]
  [DataRow(true)]
  public async Task CompilerReportsIncludedFileAsync(bool nsis)
  {
    var root = Path.GetFullPath("../../../../", AppContext.BaseDirectory);
    var path = Path.Combine(root, nsis ? "tools/nsis/3.11/nsis-3.11" : "libs/Zero.Language/output/Zero.Cli/Release/win-x64/native/zero.exe");

    if (!OperatingSystem.IsWindows() || !File.Exists(nsis ? Path.Combine(path, "makensis.exe") : path))
      Assert.Inconclusive("Local compiler binary unavailable.");

    using var fixture = new TemporaryDirectory();
    using var host = new AddinHost();

    host.Discover(Path.Combine(fixture.Path, "registry"), AppContext.BaseDirectory, Path.Combine(fixture.Path, "addins"));

    var source = Path.Combine(fixture.Path, nsis ? "main.nsi" : "main.zasm");
    var include = Path.Combine(fixture.Path, nsis ? "my header.nsh" : "my header.zh");

    await File.WriteAllTextAsync(source, nsis
      ? "OutFile \"out.exe\"\n!warning \"Check this\"\n!include \"my header.nsh\""
      : "using \"my header.zh\"");

    await File.WriteAllTextAsync(include, "; comment\nBogus");

    var result = await new CompilerService(host).BuildAsync(path, source, "Debug", false);
    Assert.IsFalse(result.Succeeded);

    var error = result.Diagnostics.Single(d => d.Severity == DiagnosticSeverity.Error);
    Assert.AreEqual(include, error.FilePath, result.Output);
    Assert.AreEqual(2, error.Line);
    Assert.Contains("BOGUS", error.Message.ToUpperInvariant());

    if (nsis)
    {
      var warning = result.Diagnostics.Single(d => d.Severity == DiagnosticSeverity.Warning);
      Assert.AreEqual(2, warning.Line, result.Output);
      Assert.AreEqual(source, warning.FilePath);
    }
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

  /// <summary>Verifies Lite.EventIPC delivery, dock rendering and real double-click navigation to a header.</summary>
  [TestMethod]
  public async Task DiagnosticsOpenIncludedSourceAsync() =>
    await HeadlessTest.RunAsync(async () =>
    {
      using var fixture = new TemporaryDirectory();
      using var events = new IdeEventService();
      var file = LocalTestFile.Create(Path.Combine(fixture.Path, "sample.zasm"));
      var header = Path.Combine(fixture.Path, "my header.zh");

      await File.WriteAllTextAsync(header, "first\nsecond\nthird");

      var dialogs = CreateDialogs(file.Object);
      dialogs.Setup(d => d.GetLocalFileAsync(header)).ReturnsAsync(LocalTestFile.Create(header).Object);

      var compiler = new Mock<ICompilerService>();

      compiler.Setup(c => c.BuildAsync("compiler", file.Object.Path.LocalPath, "Debug", false))
        .ReturnsAsync(new CompilerResult(1, "compiler output", "")
        {
          Diagnostics = [new CompilerDiagnostic(DiagnosticSeverity.Error, "Invalid operand", header, 2, 3)],
        });

      using var shell = new MainWindowViewModel(CreateEditor(), dialogs.Object, compilerService: compiler.Object, events: events);
      var window = new Window
      {
        Width = 1100,
        Height = 760,
        Content = new DockControl { Layout = shell.Layout, Factory = shell.DockFactory, InitializeFactory = false, InitializeLayout = false },
      };
      try
      {
        window.Show();
        await ExecuteAsync(shell, shell.CmdBuild);
        for (var i = 0; i < 100 && shell.ErrorList.Rows.Length == 0; i++)
          await Task.Delay(10);

        Assert.AreEqual("my header.zh", shell.ErrorList.Rows.Single().FileName);

        shell.ErrorList.Errors = false;
        Assert.IsEmpty(shell.ErrorList.Rows);

        shell.ErrorList.Errors = true;
        window.UpdateLayout();
        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();

        var row = window.GetVisualDescendants().OfType<TextBlock>().Single(t => t.Text == "Invalid operand" && t.IsEffectivelyVisible);
        var point = row.TranslatePoint(new Point(8, 8), window)!.Value;
        Assert.IsGreaterThan(380d, point.Y);

        window.MouseMove(point);

        for (var i = 0; i < 2; i++)
        {
          window.MouseDown(point, MouseButton.Left);
          window.MouseUp(point, MouseButton.Left);
        }

        for (var i = 0; i < 100 && shell.IsBusy; i++)
          await Task.Delay(10, TestContext.CancellationToken);

        window.UpdateLayout();
        Dispatcher.UIThread.RunJobs();
        Assert.AreEqual("my header.zh", shell.Editor.FileName);

        var editor = window.GetVisualDescendants().OfType<Views.Editor.EditorView>().Single(v => v.IsEffectivelyVisible);
        Assert.AreEqual(2, editor.Editor.TextArea.Caret.Line);
        Assert.AreEqual(3, editor.Editor.TextArea.Caret.Column);

        shell.CmdNextDiagnostic.Execute();
        Assert.HasCount(2, shell.Documents);

        shell.DockFactory.CloseDockable(shell.ErrorList);
        shell.CmdErrorList.Execute();
        Assert.AreSame(shell.ErrorList, ((IDock)shell.ErrorList.Owner!).ActiveDockable);

        var outputDock = (IDock)shell.ErrorList.Owner!;
        shell.DockFactory.CloseDockable(shell.ErrorList);
        shell.CmdBuildOutput.Execute();
        shell.DockFactory.CloseDockable(outputDock.ActiveDockable!);
        shell.CmdErrorList.Execute();
        window.UpdateLayout();
        Dispatcher.UIThread.RunJobs();

        Assert.Contains(v => v.IsEffectivelyVisible, window.GetVisualDescendants().OfType<Views.ErrorListView>());
      }
      finally
      {
        shell.DockFactory.ApproveApplicationClose();
        window.Close();
      }
    });

  [TestMethod]
  [DataRow(false)]
  [DataRow(true)]
  public async Task F5BuildsAndRunsTheStartupProjectAsync(bool standalone) =>
    await HeadlessTest.RunAsync(async () =>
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
  public async Task FailedBuildDisplaysDiagnosticsAndSuccessfulRetryClearsFailureAsync() =>
    await HeadlessTest.RunAsync(async () =>
    {
      using var fixture = new TemporaryDirectory();
      var file = LocalTestFile.Create(Path.Combine(fixture.Path, "sample.zasm"));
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

      Assert.Contains("unknown instruction", shell.ErrorList.Rows.Single().Item.Message);
      var dock = (Dock.Model.Controls.IToolDock)shell.ErrorList.Owner!;
      Assert.AreEqual(Alignment.Bottom, dock.Alignment);
      Assert.AreSame(shell.ErrorList, dock.ActiveDockable);
      shell.CmdBuildOutput.Execute();
      Assert.AreEqual("Output", dock.ActiveDockable?.Title);
      Assert.Contains("Elapsed:", shell.BuildOutput);
      dialogs.Verify(d => d.ShowMessageAsync(It.IsAny<string>(), It.IsAny<string>()), Times.Never);
      await ExecuteAsync(shell, shell.CmdBuild);
      Assert.IsEmpty(shell.ErrorList.Rows);

      Assert.AreEqual("Idle", shell.BuildStatus);
      Assert.IsFalse(shell.HasBuildFailed);

      dialogs.Verify(d => d.SaveFileAsync(It.IsAny<string>()), Times.Once);
      await ExecuteAsync(shell, shell.CmdClean);
      compiler.Verify(c => c.Clean(file.Object.Path.LocalPath, "Debug"), Times.Once);
    });

  [TestMethod]
  public async Task MissingCompilerExplainsHowToConfigureItAsync()
  {
    var compiler = new Mock<ICompilerService>();
    var dialogs = CreateDialogs(null);

    var shell = new MainWindowViewModel(new EditorViewModel(), dialogs.Object, compilerService: compiler.Object);
    await ExecuteAsync(shell, shell.CmdBuild);

    Assert.AreEqual("Build failure", shell.BuildStatus);
    Assert.Contains("Tools > Options > Languages", shell.BuildOutput);

    dialogs.Verify(d => d.SaveFileAsync(It.IsAny<string>()), Times.Never);
  }

  [TestMethod]
  public async Task RunFailurePreservesSuccessfulBuildDiagnosticsAndAllowsRetryAsync() =>
    await HeadlessTest.RunAsync(async () =>
    {
      using var fixture = new TemporaryDirectory();
      var file = LocalTestFile.Create(Path.Combine(fixture.Path, "sample.zasm"));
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
    });

  [TestMethod]
  public async Task SaveFailurePreventsCompilerInvocationAsync() =>
    await HeadlessTest.RunAsync(async () =>
    {
      using var fixture = new TemporaryDirectory();
      var file = LocalTestFile.Create(Path.Combine(fixture.Path, "missing-folder", "sample.zasm"));

      var compiler = new Mock<ICompilerService>();
      var editor = CreateEditor();
      editor.Text = "ret";

      var shell = new MainWindowViewModel(editor, CreateDialogs(file.Object).Object, compilerService: compiler.Object);
      await ExecuteAsync(shell, shell.CmdBuild);

      Assert.AreEqual("Build failure", shell.BuildStatus);
      Assert.IsTrue(editor.IsModified);
      Assert.Contains("missing-folder", shell.BuildOutput);

      compiler.Verify(c => c.BuildAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<bool>()), Times.Never);
    });

  /// <summary>Verifies folder export, startup persistence, solution copies, closing, and the reopened solution's F5 target.</summary>
  [TestMethod]
  public async Task SolutionCommandsSaveAndRestoreTheStartupProjectAsync() =>
    await HeadlessTest.RunAsync(async () =>
    {
      const string declaration = "<?xml version=\"1.0\" encoding=\"utf-8\"?>";
      var fixture = Directory.CreateTempSubdirectory("Zero.Ide.Build.Tests-");
      try
      {
        var folder = fixture.CreateSubdirectory("workspace").FullName;
        var first = Directory.CreateDirectory(Path.Combine(folder, "first")).FullName;
        var second = Directory.CreateDirectory(Path.Combine(folder, "second")).FullName;

        File.WriteAllText(Path.Combine(first, "First.zproj"), """<Project><Entry Path="first.zasm" /></Project>""");

        var secondProject = Path.Combine(second, "Second.zproj");
        const string legacyProject = """
<?xml version="1.0" encoding="utf-16" standalone="yes"?>
<!-- café -->
<Project><Entry Path="main.zasm" Point="start" /><IncludeDirectory Path="../headers" /></Project>
""";

        File.WriteAllText(secondProject, legacyProject, Encoding.Unicode);

        var entry = Path.Combine(second, "main.zasm");
        File.WriteAllText(entry, "start: ret");
        File.WriteAllText(Path.Combine(folder, "loose.zasm"), "ret");

        var solution = Path.Combine(folder, "Workspace.zero");
        var copyFolder = fixture.CreateSubdirectory("copies").FullName;
        var copy = Path.Combine(copyFolder, "Copy.zero");
        var dialogs = CreateDialogs(null);

        dialogs.Setup(d => d.OpenFolderAsync()).ReturnsAsync(folder);
        dialogs.Setup(d => d.SaveSolutionFileAsync("workspace.zero", folder)).ReturnsAsync(LocalTestFile.Create(solution).Object);
        dialogs.Setup(d => d.SaveSolutionFileAsync("Workspace.zero", folder)).ReturnsAsync(LocalTestFile.Create(copy).Object);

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
        Assert.StartsWith(declaration, Encoding.UTF8.GetString(File.ReadAllBytes(solution)));

        var root = explorer.Roots[0];
        Assert.AreEqual(solution, root.Path);
        Assert.IsTrue(root.Children[0].IsStartupProject);
        Assert.AreEqual("loose.zasm", root.Children[2].Name);

        explorer.SelectedNode = root.Children[1];
        Assert.AreEqual("Save Second.zproj", explorer.SaveManifestHeader);
        Assert.IsTrue(shell.CmdCloseSolution.CanExecute());
        Assert.AreEqual("Close Solution", explorer.CloseManifestHeader);
        Assert.IsTrue(explorer.CanSetStartupProject);

        File.WriteAllText(solution, XDocument.Load(solution).ToString(SaveOptions.DisableFormatting));
        await explorer.CmdSetStartupProject.Execute(root.Children[1], null);
        Assert.AreEqual(declaration, File.ReadLines(solution).First());
        Assert.IsFalse(root.Children[0].IsStartupProject);
        Assert.IsTrue(root.Children[1].IsStartupProject);
        Assert.AreEqual("start: ret", shell.Editor.ReadProjectEntryText?.Invoke());
        Assert.AreEqual("second/Second.zproj", (string?)XDocument.Load(solution).Root!.Attribute("StartupProject"));
        await ExecuteAsync(shell, shell.CmdSaveSelectedManifest);
        Assert.AreEqual("Saved Second.zproj", shell.Status);
        var projectText = Encoding.UTF8.GetString(File.ReadAllBytes(secondProject));
        Assert.StartsWith(declaration, projectText);
        Assert.Contains("<!-- café -->", projectText);

        explorer.SelectedNode = root;
        Assert.IsTrue(shell.CmdCloseSolution.CanExecute());
        Assert.AreEqual("Save Workspace.zero as...", explorer.SaveSolutionAsHeader);

        await ExecuteAsync(shell, shell.CmdSaveSelectedManifest);
        await ExecuteAsync(shell, shell.CmdSaveSolutionAs);
        Assert.AreEqual(copy, explorer.Roots[0].Path, shell.Status);
        Assert.StartsWith(declaration, Encoding.UTF8.GetString(File.ReadAllBytes(solution)));
        Assert.StartsWith(declaration, Encoding.UTF8.GetString(File.ReadAllBytes(copy)));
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
  public async Task UnregisteredSourceIsRejectedBeforeCompilerInvocationAsync() => await HeadlessTest.RunAsync(async () =>
      {
        using var fixture = new TemporaryDirectory();
        var file = LocalTestFile.Create(Path.Combine(fixture.Path, "sample.txt"));
        var compiler = new Mock<ICompilerService>();
        var shell = new MainWindowViewModel(CreateEditor(), CreateDialogs(file.Object).Object, compilerService: compiler.Object);

        await ExecuteAsync(shell, shell.CmdBuild);

        Assert.AreEqual("Build failure", shell.BuildStatus);
        Assert.Contains("No compiler is registered for '.txt'", shell.BuildOutput);
        compiler.Verify(c => c.BuildAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<bool>()), Times.Never);
      });

  /// <summary>Checks that opening and closing a workspace toggles only the Welcome Page.</summary>
  /// <param name="fileName">Manifest to open after testing a failed load.</param>
  /// <param name="header">Expected close command for the selected root.</param>
  [TestMethod]
  [DataRow("Example.zproj", "Close Project")]
  [DataRow("Example.zero", "Close Solution")]
  public async Task WelcomePageFollowsWorkspaceAsync(string fileName, string header) =>
    await HeadlessTest.RunAsync(async () =>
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
