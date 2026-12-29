// Copyright Xeno Innovations, Inc. 2026
// See the LICENSE file in the project root for more information.

using System;

namespace Zero.Ide.Extensibility.Workbench;

/// <summary>Describes an action available from a tree item's context menu.</summary>
/// <param name="Label">The text displayed in the menu.</param>
/// <param name="Execute">The callback invoked when the action is chosen.</param>
public sealed record IdeTreeItemAction(string Label, Action Execute);
