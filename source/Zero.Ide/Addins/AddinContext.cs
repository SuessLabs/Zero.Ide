// Copyright Xeno Innovations, Inc. 2026
// See the LICENSE file in the project root for more information.

using System;
using System.Collections.Generic;
using System.ComponentModel;
using Avalonia.Threading;
using Zero.Ide.Docking;
using Zero.Ide.Events;
using Zero.Ide.Extensibility;
using Zero.Ide.Extensibility.Build;
using Zero.Ide.Extensibility.Commands;
using Zero.Ide.Extensibility.Workbench;
using Zero.Ide.Services.Events;
using Zero.Ide.ViewModels;

namespace Zero.Ide.Addins;

/// <summary>Adapts IDE docking and Lite.EventIPC to the public add-in contracts.</summary>
/// <param name="shell">The window that owns the workspace and commands.</param>
/// <param name="events">The IDE event service that delivers compiler results.</param>
internal sealed class AddinContext(MainWindowViewModel shell, IIdeEventService events) : IIdeExtensionContext
{
  private readonly Dictionary<string, AddinTextPanel> _panels = new(StringComparer.Ordinal);

  /// <inheritdoc />
  public string? ActiveProjectDirectory => shell.SolutionExplorer.ActiveProjectDirectory;

  /// <inheritdoc />
  public IIdeCommandService Commands => shell.Commands;

  /// <inheritdoc />
  public string? WorkspacePath => shell.SolutionExplorer.WorkspacePath;

  /// <inheritdoc />
  public void ShowDiff(string id, string title, IdeDiff diff)
  {
    Dispatcher.UIThread.VerifyAccess();
    shell.DockFactory.ShowAddinDiff(id, title, diff);
  }

  /// <summary>Shows a panel or restores the existing panel with this identifier.</summary>
  /// <param name="id">The stable add-in panel identifier.</param>
  /// <param name="title">The display title for the dock tab.</param>
  /// <returns>The displayed panel.</returns>
  public IIdeTextPanel ShowTextPanel(string id, string title) =>
    ShowPanel(id, title, static () => new AddinTextPanel());

  /// <inheritdoc />
  public IIdeTreePanel ShowTreePanel(string id, string title) =>
    (AddinTreePanel)ShowPanel(id, title, static () => new AddinTreePanel());

  /// <inheritdoc />
  public IDisposable SubscribeToActiveProjectChanges(Action handler)
  {
    var explorer = (INotifyPropertyChanged)shell.SolutionExplorer;
    var current = ActiveProjectDirectory;

    explorer.PropertyChanged += OnSelectionChanged;
    return new UiSubscription(() => explorer.PropertyChanged -= OnSelectionChanged);

    void OnSelectionChanged(object? sender, PropertyChangedEventArgs args)
    {
      if (args.PropertyName != nameof(ActiveProjectDirectory))
        return;

      var next = ActiveProjectDirectory;
      if (current == next)
        return;

      current = next;
      handler();
    }
  }

  /// <summary>Maps compiler completion messages to public SDK events on the UI thread.</summary>
  /// <param name="handler">The add-in callback for completed compiler attempts.</param>
  /// <returns>A token that detaches the callback and skips already queued UI updates.</returns>
  public IDisposable SubscribeToBuilds(Action<IdeBuildCompletedEvent> handler) =>
    SubscribeOnUiThread<BuildCompletedEvent>(build =>
      handler(new IdeBuildCompletedEvent(
        build.ExecutionId,
        build.SourcePath,
        build.Configuration,
        build.Succeeded,
        build.ErrorMessage ?? build.Compilation?.Output ?? string.Empty)
      {
        Diagnostics = build.Compilation?.Diagnostics ?? []
      }));

  /// <inheritdoc />
  public IDisposable SubscribeToWorkspaceChanges(Action handler)
  {
    var opened = SubscribeOnUiThread<WorkspaceOpenedEvent>(_ => handler());
    var closed = SubscribeOnUiThread<WorkspaceClosedEvent>(_ => handler());

    return new UiSubscription(() =>
    {
      opened.Dispose();
      closed.Dispose();
    });
  }

  /// <summary>Creates or restores the panel associated with an extension identifier.</summary>
  /// <param name="id">The panel identifier.</param>
  /// <param name="title">The dock tab title.</param>
  /// <param name="create">The factory for a new panel of the requested kind.</param>
  /// <returns>The displayed panel instance.</returns>
  private AddinTextPanel ShowPanel(string id, string title, Func<AddinTextPanel> create)
  {
    Dispatcher.UIThread.VerifyAccess();
    if (!_panels.TryGetValue(id, out var panel))
    {
      panel = create();
      panel.Id = id;
      panel.Title = title;
      panel.CanClose = true;
      panel.CanFloat = false;
      panel.CanPin = false;
      _panels.Add(id, panel);
    }

    shell.DockFactory.ShowAddinPanel(panel);
    return panel;
  }

  /// <summary>Delivers an IDE event on the UI thread while its subscription is active.</summary>
  /// <typeparam name="TEvent">The IDE event to subscribe to.</typeparam>
  /// <param name="handler">The callback to invoke on the UI thread.</param>
  /// <returns>A token that stops delivery on disposal.</returns>
  private IDisposable SubscribeOnUiThread<TEvent>(Action<TEvent> handler) where TEvent : IdeEvent
  {
    var active = true;
    var subscription = events.Subscribe<TEvent>(async notification =>
      await Dispatcher.UIThread.InvokeAsync(() =>
      {
        if (active)
          handler(notification);
      }));

    return new UiSubscription(() =>
    {
      Dispatcher.UIThread.VerifyAccess();
      active = false;
      subscription.Dispose();
    });
  }

  /// <summary>Runs subscription cleanup on the UI thread.</summary>
  /// <param name="dispose">The callback that stops UI delivery and detaches the event subscription.</param>
  private sealed class UiSubscription(Action dispose) : IDisposable
  {
    /// <summary>Stops delivery to the add-in.</summary>
    public void Dispose() => dispose();
  }
}
