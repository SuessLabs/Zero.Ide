// Copyright Xeno Innovations, Inc. 2026
// See the LICENSE file in the project root for more information.

using System;

namespace Zero.Ide.Extensibility;

/// <summary>A Tools menu contribution whose lifetime ends when the IDE shuts down.</summary>
public interface IIdeCommand : IDisposable
{
  /// <summary>Executes the command on the IDE's UI thread.</summary>
  /// <param name="context">The host services available to this command.</param>
  void Execute(IIdeExtensionContext context);
}

/// <summary>Provides IDE functionality to an add-in without exposing shell implementation details.</summary>
public interface IIdeExtensionContext
{
  /// <summary>Gets the absolute path of the open workspace, or null when no folder is open.</summary>
  string? WorkspacePath { get; }

  /// <summary>Subscribes to workspace changes delivered on the UI thread.</summary>
  /// <param name="handler">The callback invoked after the workspace switches.</param>
  /// <returns>A token that detaches the callback when disposed.</returns>
  IDisposable SubscribeToWorkspaceChanges(Action handler);

  /// <summary>Shows or restores a docked text panel on the UI thread.</summary>
  /// <param name="id">A stable, globally unique panel identifier.</param>
  /// <param name="title">The title displayed on the dock tab.</param>
  /// <returns>The panel whose text can be updated on the UI thread.</returns>
  IIdeTextPanel ShowTextPanel(string id, string title);

  /// <summary>Subscribes to compiler attempt completions delivered on the UI thread.</summary>
  /// <param name="handler">The callback receiving each completed attempt, including failed attempts.</param>
  /// <returns>A token that stops delivery when disposed.</returns>
  IDisposable SubscribeToBuilds(Action<IdeBuildCompletedEvent> handler);
}

/// <summary>Represents a docked text panel owned by the IDE.</summary>
public interface IIdeTextPanel
{
  /// <summary>Gets or sets the panel text on the UI thread.</summary>
  string Text { get; set; }
}

/// <summary>Describes a completed compiler attempt.</summary>
/// <param name="ExecutionId">The workflow identifier for this attempt.</param>
/// <param name="SourcePath">The absolute source file path.</param>
/// <param name="Configuration">The effective build configuration.</param>
/// <param name="Succeeded">Whether compilation succeeded.</param>
/// <param name="Output">The compiler output or exception message.</param>
public sealed record IdeBuildCompletedEvent(Guid ExecutionId, string SourcePath, string Configuration, bool Succeeded, string Output);
