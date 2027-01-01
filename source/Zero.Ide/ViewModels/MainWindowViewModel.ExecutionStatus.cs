// Copyright Xeno Innovations, Inc. 2026
// See the LICENSE file in the project root for more information.

using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Avalonia.Threading;
using Zero.Ide.Events;
using Zero.Ide.Models;

namespace Zero.Ide.ViewModels;

/// <summary>Updates toolbar status from Lite.EventIPC build and process events, tracking running applications until the last one exits.</summary>
public partial class MainWindowViewModel
{
  private readonly IDisposable? _buildStatusSubscription;
  private readonly IDisposable? _programStateSubscription;
  private readonly HashSet<Guid> _runningPrograms = [];

  /// <summary>Applies compiler status received through Lite.EventIPC on Avalonia's UI dispatcher.</summary>
  /// <param name="notification">The workflow's latest build status in publication order.</param>
  /// <returns>A task that completes once the UI has applied the notification or ignored it after disposal.</returns>
  private async Task OnBuildStatusChangedEventAsync(BuildStatusChangedEvent notification)
  {
    await Dispatcher.UIThread.InvokeAsync(() =>
    {
      if (!_disposed)
        BuildState = notification.State;
    });
  }

  /// <summary>Tracks independently launched applications so toolbar running status lasts until all observed applications exit.</summary>
  /// <param name="notification">The application's correlated launch, completion, or monitoring failure event.</param>
  /// <returns>A task that completes after updating active applications and toolbar status on the UI dispatcher.</returns>
  private async Task OnProgramStateChangedEventAsync(ProgramStateChangedEvent notification)
  {
    await Dispatcher.UIThread.InvokeAsync(() =>
    {
      if (_disposed)
        return;

      var changed = notification.State == ProgramExecutionState.Running
        ? _runningPrograms.Add(notification.RunId)
        : _runningPrograms.Remove(notification.RunId);

      if (!changed)
        return;

      if (notification.State == ProgramExecutionState.Failed)
        BuildState = EditorBuildState.RunFailed;

      RaisePropertyChanged(nameof(BuildStatus));
    });
  }

  /// <summary>Publishes compiler status through Lite.EventIPC, updating directly only in standalone shells without an event service.</summary>
  /// <param name="state">The build or program-launch outcome reported by the execution workflow.</param>
  private void PublishBuildState(EditorBuildState state)
  {
    if (_events is null)
      BuildState = state;
    else
      _events.Publish(new BuildStatusChangedEvent(state));
  }
}
