// Copyright Xeno Innovations, Inc. 2026
// See the LICENSE file in the project root for more information.

using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Threading.Tasks;
using Avalonia.Threading;
using Moq;
using Zero.Compilation;
using Zero.Ide.Addins.ZeroLanguage;
using Zero.Ide.Core.Models;
using Zero.Ide.Core.Services;
using Zero.Ide.Events;
using Zero.Ide.Models;
using Zero.Ide.Services.Build;
using Zero.Ide.Services.Dialogs;
using Zero.Ide.Services.Events;
using Zero.Ide.Services.Execution;
using Zero.Ide.Tests.Helpers;
using Zero.Ide.ViewModels;
using Zero.Ide.ViewModels.Editor;

namespace Zero.Ide.Tests;

/// <summary>Verifies compiler and application toolbar status is delivered through Lite.EventIPC and follows actual process completion.</summary>
[TestClass]
[DoNotParallelize]
public class ExecutionStatusTests
{
  /// <summary>Verifies pending compilation, compiler failures, launch failures, and successful completion update the toolbar through the real bus.</summary>
  /// <param name="outcome">The compiler or program-launch outcome to simulate.</param>
  [TestMethod]
  [DataRow("success")]
  [DataRow("compiler-error")]
  [DataRow("compiler-exception")]
  [DataRow("launch-error")]
  public async Task CompilerStatusUsesEventBusAsync(string outcome)
  {
    await HeadlessTest.RunAsync(async () =>
    {
      using var events = new IdeEventService();
      var pending = new TaskCompletionSource<CompilerResult>(TaskCreationOptions.RunContinuationsAsynchronously);
      var compiler = new Mock<ICompilerService>();
      compiler.Setup(c => c.BuildAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(), false)).Returns(pending.Task);

      var runner = new Mock<IProgramRunner>();
      runner.Setup(r => r.Run(It.IsAny<string>(), It.IsAny<string>())).Throws(new IOException("Unable to launch"));

      using var fixture = new TemporaryDirectory();
      using var shell = CreateShell(fixture.Path, events, compiler.Object, runner.Object);
      var command = outcome == "launch-error" ? shell.CmdBuildAndRun : shell.CmdBuild;

      await ExpectStatusAsync(shell, "Building...", command.Execute);

      Assert.IsTrue(shell.IsBusy);
      Assert.IsTrue(shell.IsBuilding);
      var expected = outcome switch
      {
        "success" => "Idle",
        "launch-error" => "Run failure",
        _ => "Build failure"
      };

      await ExpectStatusAsync(shell, expected, () =>
      {
        if (outcome == "compiler-exception")
          pending.SetException(new IOException("Compiler failed"));
        else
          pending.SetResult(new CompilerResult(outcome == "compiler-error" ? 2 : 0, "Compiler diagnostics", "program.exe"));
      });

      await WaitForCommandAsync(shell);
      Assert.AreEqual(outcome is "compiler-error" or "compiler-exception", shell.HasBuildFailed);
      Assert.AreEqual(outcome == "launch-error", shell.HasRunFailed);
    });
  }

  /// <summary>Verifies non-debug runs remain running after launch returns and become idle only after the application's completion event.</summary>
  [TestMethod]
  public async Task ApplicationStatusLastsUntilExitAsync()
  {
    await HeadlessTest.RunAsync(async () =>
    {
      using var events = new IdeEventService();
      var compiler = new Mock<ICompilerService>();
      compiler
        .Setup(c => c.BuildAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(), false))
        .ReturnsAsync(new CompilerResult(0, "Compiled", "program.exe"));

      var runId = Guid.NewGuid();
      var runner = new Mock<IProgramRunner>();
      runner.Setup(r => r.Run(It.IsAny<string>(), It.IsAny<string>()))
        .Callback(() => events.Publish(new ProgramStateChangedEvent(runId, "program.exe", ProgramExecutionState.Running)));
      using var fixture = new TemporaryDirectory();
      using var shell = CreateShell(fixture.Path, events, compiler.Object, runner.Object);

      await ExpectStatusAsync(shell, "Running...", shell.CmdBuildAndRun.Execute);
      await WaitForCommandAsync(shell);

      Assert.IsFalse(shell.HasBuildFailed);

      runner.Verify(r => r.Run("program.exe", It.IsAny<string>()), Times.Once);
      await ExpectStatusAsync(shell, "Idle", () =>
        events.Publish(new ProgramStateChangedEvent(runId, "program.exe", ProgramExecutionState.Completed, 0)));
    });
  }

  /// <summary>Verifies status requires event delivery, supports overlapping runs, and ignores duplicate or post-disposal completion messages.</summary>
  [TestMethod]
  public async Task StatusSubscribersTrackIndependentRunsAndDisposeAsync()
  {
    await HeadlessTest.RunAsync(async () =>
    {
      var events = new Mock<IIdeEventService>();
      var buildToken = new Mock<IDisposable>();
      var runToken = new Mock<IDisposable>();

      Func<BuildStatusChangedEvent, Task>? build = null;
      Func<ProgramStateChangedEvent, Task>? program = null;
      BuildStatusChangedEvent? published = null;
      var building = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

      events
        .Setup(e => e.Subscribe(It.IsAny<Func<BuildStatusChangedEvent, Task>>()))
        .Callback<Func<BuildStatusChangedEvent, Task>>(handler => build = handler).Returns(buildToken.Object);

      events
        .Setup(e => e.Subscribe(It.IsAny<Func<ProgramStateChangedEvent, Task>>()))
        .Callback<Func<ProgramStateChangedEvent, Task>>(handler => program = handler).Returns(runToken.Object);

      events
        .Setup(e => e.Publish(It.IsAny<BuildStatusChangedEvent>()))
        .Callback<BuildStatusChangedEvent>(value =>
        {
          published = value;
          if (value.State == EditorBuildState.Building)
            building.TrySetResult();
        });

      var pending = new TaskCompletionSource<CompilerResult>(TaskCreationOptions.RunContinuationsAsynchronously);
      var compiler = new Mock<ICompilerService>();

      compiler.Setup(c => c.BuildAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(), false)).Returns(pending.Task);
      using var fixture = new TemporaryDirectory();
      using var shell = CreateShell(fixture.Path, events.Object, compiler.Object);
      shell.CmdBuild.Execute();
      await building.Task.WaitAsync(TimeSpan.FromSeconds(5));

      Assert.IsNotNull(build);
      Assert.IsNotNull(program);
      Assert.IsNotNull(published);
      Assert.AreEqual(EditorBuildState.Building, published.State);
      Assert.AreEqual("Idle", shell.BuildStatus, "Compiler callbacks must publish status rather than bypass event delivery.");

      await build(published);
      Assert.AreEqual("Building...", shell.BuildStatus);

      await build(new BuildStatusChangedEvent(EditorBuildState.Idle));
      pending.SetResult(new CompilerResult(0, "Done", "program.exe"));
      await WaitForCommandAsync(shell);

      var first = Guid.NewGuid();
      var second = Guid.NewGuid();
      await program(new ProgramStateChangedEvent(first, "first", ProgramExecutionState.Running));
      await program(new ProgramStateChangedEvent(second, "second", ProgramExecutionState.Running));
      await program(new ProgramStateChangedEvent(first, "first", ProgramExecutionState.Completed, 0));

      Assert.AreEqual("Running...", shell.BuildStatus);

      await build(new BuildStatusChangedEvent(EditorBuildState.Failed));
      Assert.AreEqual("Build failure", shell.BuildStatus, "A previous application's completion must not hide a newer build error.");

      await program(new ProgramStateChangedEvent(second, "second", ProgramExecutionState.Completed, 0));
      Assert.AreEqual("Build failure", shell.BuildStatus);

      await build(new BuildStatusChangedEvent(EditorBuildState.Idle));
      Assert.AreEqual("Idle", shell.BuildStatus);

      shell.Dispose();
      await build(new BuildStatusChangedEvent(EditorBuildState.Building));
      await program(new ProgramStateChangedEvent(Guid.NewGuid(), "late", ProgramExecutionState.Running));
      Assert.AreEqual("Idle", shell.BuildStatus);
      buildToken.Verify(token => token.Dispose(), Times.Once);
      runToken.Verify(token => token.Dispose(), Times.Once);
    });
  }

  /// <summary>Verifies the real runner publishes correlated start and completion notifications with the native application's exit code.</summary>
  [TestMethod]
  public async Task ProgramRunnerObservesNativeApplicationExitAsync()
  {
    if (!CompilationTarget.WindowsX86.CanRunOnCurrentHost && !CompilationTarget.LinuxX64.CanRunOnCurrentHost)
      Assert.Inconclusive("A supported Windows or Linux execution host is required.");

    var root = Directory.CreateTempSubdirectory("zero-run-status-").FullName;
    var source = Path.Combine(root, "program" + ZeroProjectBinding.Assembly);
    string? output = null;

    try
    {
      File.WriteAllText(source, OperatingSystem.IsWindows()
        ? "#TARGET windows-x86\n#IMPORT kernel32.dll, ExitProcess\npush 7\ncall [ExitProcess]"
        : "#TARGET linux-x64\nmov edi, 7\nmov eax, 60\nsyscall");
      var compiler = new global::Zero.Zero();

      Assert.AreEqual(ErrorCode.None, compiler.Compile(source, null, SourceType.Assembly));

      output = compiler.OutputPath!;
      using var events = new IdeEventService();
      var notifications = new List<ProgramStateChangedEvent>();
      var completed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

      using var subscription = events.Subscribe<ProgramStateChangedEvent>(notification =>
      {
        notifications.Add(notification);
        if (notification.State != ProgramExecutionState.Running)
          completed.TrySetResult();
      });

      new ProgramRunner(events).Run(output, root);
      await completed.Task.WaitAsync(TimeSpan.FromSeconds(10), TestContext.CancellationToken);

      Assert.HasCount(2, notifications);
      Assert.AreEqual(ProgramExecutionState.Running, notifications[0].State);
      Assert.AreEqual(ProgramExecutionState.Completed, notifications[1].State);
      Assert.AreEqual(notifications[0].RunId, notifications[1].RunId);
      Assert.AreEqual(7, notifications[1].ExitCode);
      Assert.AreEqual(output, notifications[1].ExecutablePath);
    }
    finally
    {
      File.Delete(source);
      if (output is not null)
        File.Delete(output);

      Directory.Delete(root);
    }
  }

  /// <summary>Creates a shell with a configured compiler and an isolated source path for event-driven build tests.</summary>
  /// <param name="directory">The directory for the saved source.</param>
  /// <param name="events">The event service to publish and subscribe through.</param>
  /// <param name="compiler">The compiler implementation used by build commands.</param>
  /// <param name="runner">The optional application runner used by build-and-run commands.</param>
  /// <returns>A main-window view model ready to save and build an untitled source file.</returns>
  private static MainWindowViewModel CreateShell(string directory, IIdeEventService events, ICompilerService compiler, IProgramRunner? runner = null)
  {
    var settings = new Mock<ISettingsService>();
    settings.SetupGet(s => s.Ide).Returns(IdeSettings.Default);
    settings.Setup(s => s.ReadAddinOptions("Compiler")).Returns(new Dictionary<string, string> { ["Path"] = "compiler" });
    var file = LocalTestFile.Create(Path.Combine(directory, "status" + ZeroProjectBinding.Assembly));

    var dialogs = new Mock<IEditorDialogService>();
    dialogs.Setup(d => d.SaveFileAsync(It.IsAny<string>())).ReturnsAsync(file.Object);
    dialogs.Setup(d => d.ShowMessageAsync(It.IsAny<string>(), It.IsAny<string>())).Returns(Task.CompletedTask);

    return new MainWindowViewModel(new EditorViewModel(settings.Object), dialogs.Object, compilerService: compiler, programRunner: runner, events: events);
  }

  /// <summary>Triggers an operation and waits for its event-driven toolbar status on the UI dispatcher.</summary>
  /// <param name="shell">The shell whose toolbar status is observed.</param>
  /// <param name="expected">The status text expected after the operation's event is delivered.</param>
  /// <param name="action">The action that starts or completes the operation.</param>
  /// <returns>A task that completes when the status arrives or fails after the timeout.</returns>
  private static async Task ExpectStatusAsync(MainWindowViewModel shell, string expected, Action action)
  {
    var changed = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
    PropertyChangedEventHandler listener = (_, e) =>
    {
      if (e.PropertyName == nameof(shell.BuildStatus) && shell.BuildStatus == expected)
        changed.TrySetResult(Dispatcher.UIThread.CheckAccess());
    };
    shell.PropertyChanged += listener;
    try
    {
      action();
      Assert.IsTrue(await changed.Task.WaitAsync(TimeSpan.FromSeconds(5)));
      Assert.AreEqual(expected, shell.BuildStatus);
    }
    finally
    {
      shell.PropertyChanged -= listener;
    }
  }

  /// <summary>Waits for the shell command to finish before its headless UI session is disposed.</summary>
  /// <param name="shell">The shell reporting command completion through its busy property.</param>
  /// <returns>A task that completes when the command is no longer busy.</returns>
  private static async Task WaitForCommandAsync(MainWindowViewModel shell)
  {
    if (!shell.IsBusy)
      return;

    var finished = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
    PropertyChangedEventHandler listener = (_, e) =>
    {
      if (e.PropertyName == nameof(shell.IsBusy) && !shell.IsBusy)
        finished.TrySetResult();
    };

    shell.PropertyChanged += listener;

    try
    {
      await finished.Task.WaitAsync(TimeSpan.FromSeconds(5));
    }
    finally
    {
      shell.PropertyChanged -= listener;
    }
  }

  public TestContext TestContext { get; set; }
}
