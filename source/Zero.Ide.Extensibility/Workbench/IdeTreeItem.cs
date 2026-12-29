// Copyright Xeno Innovations, Inc. 2026
// See the LICENSE file in the project root for more information.

using System;
using System.Collections.Generic;

namespace Zero.Ide.Extensibility.Workbench;

/// <summary>Describes a tree section or an item that can be opened.</summary>
/// <param name="Label">The text displayed in the tree.</param>
/// <param name="Children">The child items, if any.</param>
/// <param name="Open">The optional action invoked when the item is double-clicked.</param>
public sealed record IdeTreeItem(string Label, IReadOnlyList<IdeTreeItem>? Children = null, Action? Open = null)
{
  /// <summary>Gets the optional action shown in the item's context menu.</summary>
  public IdeTreeItemAction? ContextAction { get; init; }
}
