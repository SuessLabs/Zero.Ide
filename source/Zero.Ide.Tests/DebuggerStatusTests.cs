// Copyright Xeno Innovations, Inc. 2026
// See the LICENSE file in the project root for more information.

using System;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Data;
using Avalonia.Threading;
using Moq;
using Prism.Container.DryIoc;
using Prism.Ioc;
using Zero.Dbg;
using Zero.Ide.Events;
using Zero.Ide.Services.Dialogs;
using Zero.Ide.Services.Events;
using Zero.Ide.ViewModels;
using Zero.Ide.ViewModels.Editor;

namespace Zero.Ide.Tests;

/// <summary>Verifies running, paused, breakpoint, and idle toolbar status is delivered through Lite.EventIPC and follows the current debugger lifecycle.</summary>
[TestClass]
[DoNotParallelize]
public class DebuggerStatusTests
{
  /// <summary>Verifies the DI-resolved shell and bound toolbar text continue receiving debugger status after garbage collection.</summary>
  [TestMethod]
  public async Task BoundStatusSurvivesGarbageCollectionAsync()
  {
    await HeadlessTest.RunAsync(async () =>
    {
      using var events = new IdeEventService();
      var session = new Mock<IDebugSession>();
      var container = new DryIocContainerExtension();
      container.RegisterInstance<IIdeEventService>(events);
      container.RegisterInstance<IDebugSession>(session.Object);
      container.RegisterInstance<IEditorDialogService>(Mock.Of<IEditorDialogService>());
      container.RegisterSingleton<EditorViewModel>();
      container.RegisterSingleton<MainWindowViewModel>();

      using var shell = container.Resolve<MainWindowViewModel>();
      var text = new TextBlock();
      using var binding = text.Bind(TextBlock.TextProperty, new Binding(nameof(shell.BuildStatus)));
      var window = new Window { Content = text, DataContext = shell };

      try
      {
        window.Show();
        Assert.AreEqual("Idle", text.Text);
        foreach (var state in new[] { DebugState.Running, DebugState.Paused, DebugState.Running, DebugState.Exited })
        {
          GC.Collect();
          GC.WaitForPendingFinalizers();
          GC.Collect();

          var reason = state == DebugState.Paused ? DebugStopReasons.Breakpoint : state.ToString();
          var expected = state switch
          {
            DebugState.Running => "Running...",
            DebugState.Paused => "Paused: (Breakpoint)",
            _ => "Idle",
          };

          await ExpectStatusAsync(shell, expected, () =>
            session.Raise(s => s.Changed += null, session.Object, new DebugSnapshot(state, reason)));

          Assert.AreEqual(expected, text.Text, "The actual bound TextBlock must reflect event delivery after collection.");
        }
      }
      finally
      {
        window.Close();
      }
    });
  }

  /// <summary>Verifies the real event bus marshals breakpoint status onto the UI thread and clears it when execution leaves the breakpoint.</summary>
  /// <param name="nextState">The debugger state entered after a breakpoint pause.</param>
  /// <param name="reason">The description of the subsequent debugger state or pause.</param>
  [TestMethod]
  [DataRow(DebugState.Running, "Running")]
  [DataRow(DebugState.Exited, "Exited")]
  [DataRow(DebugState.Faulted, "Debugger failure")]
  [DataRow(DebugState.Paused, DebugStopReasons.StepComplete)]
  [DataRow(DebugState.Paused, "Paused")]
  [DataRow(DebugState.Paused, "Program entry")]
  public async Task BreakpointStatusUsesEventBusAndClearsOnTransitionAsync(DebugState nextState, string reason)
  {
    await HeadlessTest.RunAsync(async () =>
    {
      using var events = new IdeEventService();
      var session = new Mock<IDebugSession>();
      using var shell = new MainWindowViewModel(new EditorViewModel(), Mock.Of<IEditorDialogService>(), debugSession: session.Object, events: events);
      var initial = shell.BuildStatus;
      var changed = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
      shell.PropertyChanged += (_, e) =>
      {
        if (e.PropertyName == nameof(shell.BuildStatus) && shell.BuildStatus == "Paused: (Breakpoint)")
          changed.TrySetResult(Dispatcher.UIThread.CheckAccess());
      };

      session.Raise(s => s.Changed += null, session.Object, new DebugSnapshot(DebugState.Paused, DebugStopReasons.Breakpoint));
      Assert.IsTrue(await changed.Task.WaitAsync(TimeSpan.FromSeconds(5)), "Toolbar notifications must run on the UI dispatcher.");
      Assert.AreEqual("Paused: (Breakpoint)", shell.BuildStatus);
      var buildOutcome = shell.BuildState;

      var expected = nextState switch
      {
        DebugState.Running => "Running...",
        DebugState.Paused => "Paused",
        _ => initial,
      };
      await ExpectStatusAsync(shell, expected, () =>
        session.Raise(s => s.Changed += null, session.Object, new DebugSnapshot(nextState, reason)));

      Assert.AreEqual(buildOutcome, shell.BuildState, "Debugger status must not overwrite the compiler result.");
    });
  }

  /// <summary>Verifies toolbar text requires event delivery and delayed notifications cannot restore stale debugger status or update a disposed shell.</summary>
  [TestMethod]
  public async Task DelayedEventsAndDisposedSubscriptionsCannotRestorePausedStatusAsync()
  {
    await HeadlessTest.RunAsync(async () =>
    {
      var events = new Mock<IIdeEventService>();
      var subscription = new Mock<IDisposable>();
      Func<DebugStateChangedEvent, Task>? handler = null;
      DebugStateChangedEvent? published = null;

      events.Setup(service => service.Subscribe(It.IsAny<Func<DebugStateChangedEvent, Task>>()))
        .Callback<Func<DebugStateChangedEvent, Task>>(callback => handler = callback)
        .Returns(subscription.Object);

      events.Setup(service => service.Publish(It.IsAny<DebugStateChangedEvent>()))
        .Callback<DebugStateChangedEvent>(notification => published = notification);

      var session = new Mock<IDebugSession>();
      using var shell = new MainWindowViewModel(new EditorViewModel(), Mock.Of<IEditorDialogService>(), debugSession: session.Object, events: events.Object);
      var initial = shell.BuildStatus;

      session.Raise(s => s.Changed += null, session.Object, new DebugSnapshot(DebugState.Paused, DebugStopReasons.Breakpoint));
      Assert.IsNotNull(handler);
      Assert.IsNotNull(published);
      Assert.AreEqual(initial, shell.BuildStatus, "The direct debugger callback must publish rather than set breakpoint toolbar text.");

      var breakpoint = published;
      await handler(breakpoint);
      Assert.AreEqual("Paused: (Breakpoint)", shell.BuildStatus);

      session.Raise(s => s.Changed += null, session.Object, new DebugSnapshot(DebugState.Running, "Running"));
      var running = published!;
      Assert.AreEqual("Paused: (Breakpoint)", shell.BuildStatus, "Running text must also require event delivery.");

      await handler(running);
      await handler(breakpoint);
      Assert.AreEqual("Running...", shell.BuildStatus);

      session.Raise(s => s.Changed += null, session.Object, new DebugSnapshot(DebugState.Exited, "Exited"));
      var exited = published!;
      Assert.AreEqual("Running...", shell.BuildStatus, "Idle text must require delivery of the session-ending transition.");

      await handler(exited);
      await handler(running);
      Assert.AreEqual("Idle", shell.BuildStatus, "A delayed running notification must not restore running text after exit.");

      session.Raise(s => s.Changed += null, session.Object, new DebugSnapshot(DebugState.Running, "Running"));
      await handler(published!);
      await handler(exited);
      Assert.AreEqual("Running...", shell.BuildStatus, "A previous session's exit must not reset a running session.");

      session.Raise(s => s.Changed += null, session.Object, new DebugSnapshot(DebugState.Paused, "Program entry"));
      await handler(published!);
      await handler(breakpoint);
      Assert.AreEqual("Paused", shell.BuildStatus, "Entry and step pauses must not be mislabeled as breakpoint hits.");

      session.Raise(s => s.Changed += null, session.Object, new DebugSnapshot(DebugState.Paused, DebugStopReasons.Breakpoint));
      shell.Dispose();
      shell.Dispose();
      await handler(published!);
      Assert.AreEqual("Paused", shell.BuildStatus);
      subscription.Verify(token => token.Dispose(), Times.Once);
    });
  }

  /// <summary>Verifies real Lite.EventIPC delivery drives running, breakpoint, resumed, and ended toolbar states in sequence.</summary>
  /// <param name="endState">The terminal state entered when debugging ends.</param>
  [TestMethod]
  [DataRow(DebugState.Exited)]
  [DataRow(DebugState.Faulted)]
  public async Task RunningBreakpointResumeAndEndUseEventBusAsync(DebugState endState)
  {
    await HeadlessTest.RunAsync(async () =>
    {
      using var events = new IdeEventService();
      var session = new Mock<IDebugSession>();
      using var shell = new MainWindowViewModel(new EditorViewModel(), Mock.Of<IEditorDialogService>(), debugSession: session.Object, events: events);
      Assert.AreEqual("Idle", shell.BuildStatus);

      await ExpectStatusAsync(shell, "Running...", () =>
        session.Raise(s => s.Changed += null, session.Object, new DebugSnapshot(DebugState.Running, "Running")));

      await ExpectStatusAsync(shell, "Paused", () =>
        session.Raise(s => s.Changed += null, session.Object, new DebugSnapshot(DebugState.Paused, "Paused")));

      await ExpectStatusAsync(shell, "Running...", () =>
        session.Raise(s => s.Changed += null, session.Object, new DebugSnapshot(DebugState.Running, "Continuing")));

      await ExpectStatusAsync(shell, "Paused: (Breakpoint)", () =>
        session.Raise(s => s.Changed += null, session.Object, new DebugSnapshot(DebugState.Paused, DebugStopReasons.Breakpoint)));

      await ExpectStatusAsync(shell, "Paused", () =>
        session.Raise(s => s.Changed += null, session.Object, new DebugSnapshot(DebugState.Paused, DebugStopReasons.StepComplete)));

      await ExpectStatusAsync(shell, "Running...", () =>
        session.Raise(s => s.Changed += null, session.Object, new DebugSnapshot(DebugState.Running, "Continuing")));

      await ExpectStatusAsync(shell, "Idle", () =>
        session.Raise(s => s.Changed += null, session.Object, new DebugSnapshot(endState, "Debugging ended")));
    });
  }

  /// <summary>Waits for a toolbar status change caused by a debugger transition and verifies delivery occurs on Avalonia's UI thread.</summary>
  /// <param name="shell">The main-window view model receiving event-driven debugger status.</param>
  /// <param name="expected">The toolbar text expected after event delivery.</param>
  /// <param name="transition">The action that raises the debugger transition to publish.</param>
  /// <returns>A task that completes after the expected status arrives or fails after the test timeout.</returns>
  private static async Task ExpectStatusAsync(MainWindowViewModel shell, string expected, Action transition)
  {
    var changed = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
    System.ComponentModel.PropertyChangedEventHandler listener = (_, e) =>
    {
      if (e.PropertyName == nameof(shell.BuildStatus) && shell.BuildStatus == expected)
        changed.TrySetResult(Dispatcher.UIThread.CheckAccess());
    };
    shell.PropertyChanged += listener;
    try
    {
      transition();
      Assert.IsTrue(await changed.Task.WaitAsync(TimeSpan.FromSeconds(5)), "Status updates must arrive on the UI dispatcher.");
      Assert.AreEqual(expected, shell.BuildStatus);
    }
    finally
    {
      shell.PropertyChanged -= listener;
    }
  }
}
