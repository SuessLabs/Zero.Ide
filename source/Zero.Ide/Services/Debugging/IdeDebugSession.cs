// Copyright Xeno Innovations, Inc. 2026
// See the LICENSE file in the project root for more information.

using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Avalonia.Threading;
using Zero.Dbg;
using Zero.Dbg.WinPe;

namespace Zero.Ide.Services.Debugging;

/// <summary>Keeps native debug events off the UI thread and marshals immutable snapshots back to it.</summary>
public sealed class IdeDebugSession : IDebugSession
{
  private readonly WinPeDebugSession _session = new();

  /// <summary>Subscribes to snapshots from the native debugger.</summary>
  public IdeDebugSession() => _session.Changed += OnChanged;

  /// <summary>Raised on the UI thread when the debugger publishes a snapshot.</summary>
  public event EventHandler<DebugSnapshot>? Changed;

  /// <summary>Gets the latest native debugger snapshot.</summary>
  public DebugSnapshot Snapshot => _session.Snapshot;

  /// <summary>Resumes the paused target.</summary>
  public void Continue() => _session.Continue();

  /// <summary>Detaches snapshot notifications and releases the native session.</summary>
  /// <returns>An operation that completes after the session is disposed.</returns>
  public async ValueTask DisposeAsync()
  {
    _session.Changed -= OnChanged;
    await _session.DisposeAsync();
  }

  /// <summary>Launches a target under the native debugger.</summary>
  /// <param name="options">Debugger launch settings for the target program.</param>
  /// <returns>A task that completes when the debugger handles the launch request.</returns>
  public Task LaunchAsync(DebugLaunchOptions options) =>
    _session.LaunchAsync(options);

  /// <summary>Requests a break in the running target.</summary>
  public void Pause() => _session.Pause();

  /// <summary>Replaces the requested source breakpoints in the native session.</summary>
  /// <param name="breakpoints">Source locations where execution should pause.</param>
  public void SetBreakpoints(IReadOnlyList<SourceBreakpoint> breakpoints) =>
    _session.SetBreakpoints(breakpoints);

  /// <summary>Executes the next source step without stepping into calls.</summary>
  public void StepOver() => _session.StepOver();

  /// <summary>Requests termination of the current debug session.</summary>
  /// <returns>A task that completes when the session stops.</returns>
  public Task StopAsync() => _session.StopAsync();

  /// <summary>Posts the new debugger snapshot to the Avalonia dispatcher.</summary>
  /// <param name="sender">The native session that raised the notification.</param>
  /// <param name="snapshot">The debugger state to publish to the UI.</param>
  private void OnChanged(object? sender, DebugSnapshot snapshot) =>
    Dispatcher.UIThread.Post(() => Changed?.Invoke(this, snapshot));
}
