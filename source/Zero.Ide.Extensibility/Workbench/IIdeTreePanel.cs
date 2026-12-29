// Copyright Xeno Innovations, Inc. 2026
// See the LICENSE file in the project root for more information.

using System;
using System.Collections.Generic;

namespace Zero.Ide.Extensibility.Workbench;

/// <summary>Represents a docked tree with a text header.</summary>
public interface IIdeTreePanel : IIdeTextPanel
{
  /// <summary>Raised when the user hides the tool so the add-in can release live subscriptions.</summary>
  event Action? Hidden;

  /// <summary>Gets or sets an optional text input and submit action on the UI thread.</summary>
  IdeTreePanelInput? Input { get; set; }

  /// <summary>Gets or sets the current text in the panel's input field on the UI thread.</summary>
  string InputText { get; set; }

  /// <summary>Gets or sets the tree roots on the UI thread.</summary>
  IReadOnlyList<IdeTreeItem> Items { get; set; }
}
