// Copyright Xeno Innovations, Inc. 2026
// See the LICENSE file in the project root for more information.

using System;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Zero.Ide.Models;

namespace Zero.Ide.Views.Debugging;

/// <summary>Displays debugger state and supports copying values.</summary>
public partial class DebuggerView : UserControl
{
  /// <summary>Initializes the debugger controls.</summary>
  public DebuggerView() => InitializeComponent();

  /// <summary>Copies the selected debugger entry to the clipboard.</summary>
  /// <param name="sender">The event source.</param>
  /// <param name="e">The routed event data.</param>
  private async void OnCopyEntryAsync(object? sender, RoutedEventArgs e)
  {
    if (sender is MenuItem { Tag: string text } && TopLevel.GetTopLevel(this)?.Clipboard is { } clipboard)
      await clipboard.SetTextAsync(text);
  }

  /// <summary>Handles the copy shortcut in the values tree.</summary>
  /// <param name="sender">The event source.</param>
  /// <param name="e">The key event data.</param>
  private async void OnValuesKeyDownAsync(object? sender, KeyEventArgs e)
  {
    var modifier = OperatingSystem.IsMacOS() ? KeyModifiers.Meta : KeyModifiers.Control;
    if (e.Key != Key.C || e.KeyModifiers != modifier || ValuesTree.SelectedItem is not DebugValueNode node)
      return;

    if (TopLevel.GetTopLevel(this)?.Clipboard is { } clipboard)
    {
      e.Handled = true;
      await clipboard.SetTextAsync(node.Value);
    }
  }
}
