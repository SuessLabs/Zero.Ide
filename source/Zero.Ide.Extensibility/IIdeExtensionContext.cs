// Copyright Xeno Innovations, Inc. 2026
// See the LICENSE file in the project root for more information.

using System;
using Zero.Ide.Extensibility.Build;
using Zero.Ide.Extensibility.Commands;
using Zero.Ide.Extensibility.Workbench;

namespace Zero.Ide.Extensibility;

/// <summary>Provides IDE functionality to an add-in without exposing shell implementation details.</summary>
public interface IIdeExtensionContext
{
  /// <summary>Gets the selected project's directory, falling back to the open solution or folder.</summary>
  string? ActiveProjectDirectory => WorkspacePath;

  /// <summary>Gets this window's shared commands.</summary>
  IIdeCommandService Commands { get; }

  /// <summary>Gets the absolute path of the open workspace, or null when no folder is open.</summary>
  string? WorkspacePath { get; }

  /// <summary>Opens or updates a read-only side-by-side diff document on the UI thread.</summary>
  /// <param name="id">The stable identifier for this comparison.</param>
  /// <param name="title">The document tab title.</param>
  /// <param name="diff">The comparison headings and aligned rows.</param>
  void ShowDiff(string id, string title, IdeDiff diff);

  /// <summary>Shows or restores a docked text panel on the UI thread.</summary>
  /// <param name="id">A stable, globally unique panel identifier.</param>
  /// <param name="title">The title displayed on the dock tab.</param>
  /// <returns>The panel whose text can be updated on the UI thread.</returns>
  IIdeTextPanel ShowTextPanel(string id, string title);

  /// <summary>Shows or restores a docked tree panel on the UI thread.</summary>
  /// <param name="id">The stable identifier for the panel.</param>
  /// <param name="title">The title of the dock tab.</param>
  /// <returns>The tree panel owned by the IDE.</returns>
  IIdeTreePanel ShowTreePanel(string id, string title);

  /// <summary>Observes changes to <see cref="ActiveProjectDirectory"/> on the UI thread.</summary>
  /// <param name="handler">Callback invoked when the active project directory changes.</param>
  /// <returns>A subscription to dispose when the consumer detaches.</returns>
  IDisposable SubscribeToActiveProjectChanges(Action handler) => SubscribeToWorkspaceChanges(handler);

  /// <summary>Subscribes to compiler attempt completions delivered on the UI thread.</summary>
  /// <param name="handler">The callback receiving each completed attempt, including failed attempts.</param>
  /// <returns>A token that stops delivery when disposed.</returns>
  IDisposable SubscribeToBuilds(Action<IdeBuildCompletedEvent> handler);

  /// <summary>Subscribes to workspace changes delivered on the UI thread.</summary>
  /// <param name="handler">The callback invoked after the workspace switches.</param>
  /// <returns>A token that detaches the callback when disposed.</returns>
  IDisposable SubscribeToWorkspaceChanges(Action handler);
}
