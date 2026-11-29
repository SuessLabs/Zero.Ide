// Copyright Xeno Innovations, Inc. 2026
// See the LICENSE file in the project root for more information.

using System;
using System.Collections.Generic;
using Avalonia.Threading;
using Zero.Ide.Docking;
using Zero.Ide.Events;
using Zero.Ide.Extensibility;

namespace Zero.Ide.Services;

/// <summary>Adapts IDE docking and Lite.EventIPC to the public add-in contracts.</summary>
/// <param name="dock">The factory that places add-in panels in the workspace.</param>
/// <param name="events">The IDE event service that delivers compiler results.</param>
internal sealed class AddinContext(EditorDockFactory dock, IIdeEventService events) : IIdeExtensionContext
{
  private readonly Dictionary<string, AddinTextPanel> _panels = new(StringComparer.Ordinal);

  /// <summary>Shows a panel or restores the existing panel with this identifier.</summary>
  /// <param name="id">The stable add-in panel identifier.</param>
  /// <param name="title">The display title for the dock tab.</param>
  /// <returns>The displayed panel.</returns>
  public IIdeTextPanel ShowTextPanel(string id, string title)
  {
    Dispatcher.UIThread.VerifyAccess();
    if (!_panels.TryGetValue(id, out var panel))
    {
      panel = new AddinTextPanel { Id = id, Title = title, CanClose = true, CanFloat = false, CanPin = false };
      _panels.Add(id, panel);
    }

    dock.ShowAddinPanel(panel);
    return panel;
  }

  /// <summary>Maps compiler completion messages to public SDK events on the UI thread.</summary>
  /// <param name="handler">The add-in callback for completed compiler attempts.</param>
  /// <returns>A token that detaches the callback and skips already queued UI updates.</returns>
  public IDisposable SubscribeToBuilds(Action<IdeBuildCompletedEvent> handler)
  {
    var active = true;
    var subscription = events.Subscribe<BuildCompletedEvent>(async build =>
      await Dispatcher.UIThread.InvokeAsync(() =>
      {
        if (active)
          handler(new IdeBuildCompletedEvent(build.ExecutionId, build.SourcePath, build.Configuration,
            build.Succeeded, build.ErrorMessage ?? build.Compilation?.Output ?? string.Empty));
      }));

    return new BuildSubscription(() =>
    {
      Dispatcher.UIThread.VerifyAccess();
      active = false;
      subscription.Dispose();
    });
  }

  /// <summary>Runs subscription cleanup on the UI thread.</summary>
  /// <param name="dispose">The callback that stops UI delivery and detaches the event subscription.</param>
  private sealed class BuildSubscription(Action dispose) : IDisposable
  {
    /// <summary>Stops delivery to the add-in.</summary>
    public void Dispose() => dispose();
  }
}
