// Copyright Xeno Innovations, Inc. 2026
// See the LICENSE file in the project root for more information.

using System;
using System.Collections.Generic;

namespace Zero.Ide.Extensibility;

/// <summary>A Tools menu contribution whose lifetime ends when the IDE shuts down.</summary>
public interface IIdeCommand : IDisposable
{
  /// <summary>Executes the command on the IDE's UI thread.</summary>
  /// <param name="context">The host services available to this command.</param>
  void Execute(IIdeExtensionContext context);
}

/// <summary>Optional contract for status bar controls that need IDE services.</summary>
public interface IIdeContextAware
{
  /// <summary>Called once on the UI thread before the control joins its window.</summary>
  void Initialize(IIdeExtensionContext context);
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

  /// <summary>Shows or restores a docked tree panel on the UI thread.</summary>
  /// <param name="id">The stable identifier for the panel.</param>
  /// <param name="title">The title of the dock tab.</param>
  /// <returns>The tree panel owned by the IDE.</returns>
  IIdeTreePanel ShowTreePanel(string id, string title);

  /// <summary>Opens or updates a read-only side-by-side diff document on the UI thread.</summary>
  /// <param name="id">The stable identifier for this comparison.</param>
  /// <param name="title">The document tab title.</param>
  /// <param name="diff">The comparison headings and aligned rows.</param>
  void ShowDiff(string id, string title, IdeDiff diff);

  /// <summary>Subscribes to compiler attempt completions delivered on the UI thread.</summary>
  /// <param name="handler">The callback receiving each completed attempt, including failed attempts.</param>
  /// <returns>A token that stops delivery when disposed.</returns>
  IDisposable SubscribeToBuilds(Action<IdeBuildCompletedEvent> handler);
}

/// <summary>Represents a docked tree with a text header.</summary>
public interface IIdeTreePanel : IIdeTextPanel
{
  /// <summary>Gets or sets the tree roots on the UI thread.</summary>
  IReadOnlyList<IdeTreeItem> Items { get; set; }

  /// <summary>Gets or sets an optional text input and submit action on the UI thread.</summary>
  IdeTreePanelInput? Input { get; set; }

  /// <summary>Gets or sets the current text in the panel's input field on the UI thread.</summary>
  string InputText { get; set; }
}

/// <summary>Describes a text input with a submit button for a tree panel.</summary>
/// <param name="Prompt">The placeholder and accessible name of the input field.</param>
/// <param name="ButtonLabel">The text displayed on the submit button.</param>
/// <param name="Submit">The callback receiving the entered text.</param>
/// <param name="CanSubmit">Whether the add-in currently allows submission.</param>
public sealed record IdeTreePanelInput(string Prompt, string ButtonLabel, Action<string> Submit, bool CanSubmit = false);

/// <summary>Describes a tree section or an item that can be opened.</summary>
/// <param name="Label">The text displayed in the tree.</param>
/// <param name="Children">The child items, if any.</param>
/// <param name="Open">The optional action invoked when the item is double-clicked.</param>
public sealed record IdeTreeItem(string Label, IReadOnlyList<IdeTreeItem>? Children = null, Action? Open = null)
{
  /// <summary>Gets the optional action shown in the item's context menu.</summary>
  public IdeTreeItemAction? ContextAction { get; init; }
}

/// <summary>Describes an action available from a tree item's context menu.</summary>
/// <param name="Label">The text displayed in the menu.</param>
/// <param name="Execute">The callback invoked when the action is chosen.</param>
public sealed record IdeTreeItemAction(string Label, Action Execute);

/// <summary>Describes the contents of an aligned, read-only diff.</summary>
/// <param name="LeftTitle">The label for the original version.</param>
/// <param name="RightTitle">The label for the modified version.</param>
/// <param name="Rows">The aligned lines to display.</param>
public sealed record IdeDiff(string LeftTitle, string RightTitle, IReadOnlyList<IdeDiffRow> Rows);

/// <summary>Contains one aligned row of a side-by-side diff.</summary>
/// <param name="Left">The original line and line number, or an empty string.</param>
/// <param name="Right">The modified line and line number, or an empty string.</param>
/// <param name="Removed">Whether the original line was removed.</param>
/// <param name="Added">Whether the modified line was added.</param>
public sealed record IdeDiffRow(string Left, string Right, bool Removed = false, bool Added = false);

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
