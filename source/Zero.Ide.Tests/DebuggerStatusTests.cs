// Copyright Xeno Innovations, Inc. 2026
// See the LICENSE file in the project root for more information.

using System;
using System.Threading.Tasks;
using Avalonia.Threading;
using Moq;
using Zero.Dbg;
using Zero.Ide.Events;
using Zero.Ide.Services;
using Zero.Ide.ViewModels;

namespace Zero.Ide.Tests;

/// <summary>Verifies breakpoint toolbar status is delivered through Lite.EventIPC and follows the current debugger lifecycle.</summary>
[TestClass]
[DoNotParallelize]
public class DebuggerStatusTests
{
  /// <summary>Verifies the real event bus marshals breakpoint status onto the UI thread and clears it when execution leaves the breakpoint.</summary>
  /// <param name="nextState">The debugger state entered after a breakpoint pause.</param>
  /// <param name="reason">The description of the subsequent debugger state or pause.</param>
  [TestMethod]
  [DataRow(DebugState.Running, "Running")]
  [DataRow(DebugState.Exited, "Exited")]
  [DataRow(DebugState.Faulted, "Debugger failure")]
  [DataRow(DebugState.Paused, DebugStopReasons.StepComplete)]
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
        if (e.PropertyName == nameof(shell.BuildStatus) && shell.BuildStatus == "Paused: Breakpoint hit")
          changed.TrySetResult(Dispatcher.UIThread.CheckAccess());
      };

      session.Raise(s => s.Changed += null, session.Object, new DebugSnapshot(DebugState.Paused, DebugStopReasons.Breakpoint));
      Assert.IsTrue(await changed.Task.WaitAsync(TimeSpan.FromSeconds(5)), "Toolbar notifications must run on the UI dispatcher.");
      Assert.AreEqual("Paused: Breakpoint hit", shell.BuildStatus);
      var buildOutcome = shell.BuildState;

      session.Raise(s => s.Changed += null, session.Object, new DebugSnapshot(nextState, reason));
      Assert.AreEqual(initial, shell.BuildStatus);
      Assert.AreEqual(buildOutcome, shell.BuildState, "Debugger status must not overwrite the compiler result.");
    });
  }

  /// <summary>Verifies breakpoint text requires the event subscription and delayed notifications cannot restore stale paused status or update a disposed shell.</summary>
  [TestMethod]
  public async Task DelayedEventsAndDisposedSubscriptionsCannotRestorePausedStatusAsync()
  {
    await HeadlessTest.RunAsync(async () =>
    {
      var events = new Mock<IIdeEventService>();
      var subscription = new Mock<IDisposable>();
      Func<DebugStoppedEvent, Task>? handler = null;
      DebugStoppedEvent? published = null;
      events.Setup(service => service.Subscribe(It.IsAny<Func<DebugStoppedEvent, Task>>()))
        .Callback<Func<DebugStoppedEvent, Task>>(callback => handler = callback)
        .Returns(subscription.Object);
      events.Setup(service => service.Publish(It.IsAny<DebugStoppedEvent>()))
        .Callback<DebugStoppedEvent>(notification => published = notification);
      var session = new Mock<IDebugSession>();
      using var shell = new MainWindowViewModel(new EditorViewModel(), Mock.Of<IEditorDialogService>(), debugSession: session.Object, events: events.Object);
      var initial = shell.BuildStatus;

      session.Raise(s => s.Changed += null, session.Object, new DebugSnapshot(DebugState.Paused, DebugStopReasons.Breakpoint));
      Assert.IsNotNull(handler);
      Assert.IsNotNull(published);
      Assert.AreEqual(initial, shell.BuildStatus, "The direct debugger callback must publish rather than set breakpoint toolbar text.");
      var breakpoint = published;
      await handler(breakpoint);
      Assert.AreEqual("Paused: Breakpoint hit", shell.BuildStatus);

      session.Raise(s => s.Changed += null, session.Object, new DebugSnapshot(DebugState.Running, "Running"));
      await handler(breakpoint);
      Assert.AreEqual(initial, shell.BuildStatus);
      session.Raise(s => s.Changed += null, session.Object, new DebugSnapshot(DebugState.Paused, "Program entry"));
      await handler(published!);
      await handler(breakpoint);
      Assert.AreEqual(initial, shell.BuildStatus, "Entry and step pauses must not be mislabeled as breakpoint hits.");

      session.Raise(s => s.Changed += null, session.Object, new DebugSnapshot(DebugState.Paused, DebugStopReasons.Breakpoint));
      shell.Dispose();
      shell.Dispose();
      await handler(published!);
      Assert.AreEqual(initial, shell.BuildStatus);
      subscription.Verify(token => token.Dispose(), Times.Once);
    });
  }
}
