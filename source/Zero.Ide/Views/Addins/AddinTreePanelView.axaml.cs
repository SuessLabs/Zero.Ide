// Copyright Xeno Innovations, Inc. 2026
// See the LICENSE file in the project root for more information.

using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using Zero.Ide.Extensibility.Workbench;

namespace Zero.Ide.Views.Addins;

/// <summary>Displays an add-in's hierarchy and opens the item that was double-clicked.</summary>
internal partial class AddinTreePanelView : UserControl
{
  /// <summary>Creates the add-in tree view.</summary>
  public AddinTreePanelView()
  {
    InitializeComponent();
    PanelTree.AddHandler(PointerReleasedEvent, OnTreePointerReleased, RoutingStrategies.Tunnel);
  }

  /// <summary>Opens a leaf item without treating clicks on empty space as item actions.</summary>
  /// <param name="sender">The tree receiving the gesture.</param>
  /// <param name="e">The gesture identifying the clicked element.</param>
  private void OnItemDoubleTapped(object? sender, TappedEventArgs e)
  {
    if (FindItem(e.Source)?.DataContext is IdeTreeItem { Open: { } open })
    {
      e.Handled = true;
      open();
    }
  }

  /// <summary>Shows the context action for the right-clicked row.</summary>
  /// <param name="sender">The tree receiving the pointer event.</param>
  /// <param name="e">The pointer event identifying the row and mouse button.</param>
  private void OnTreePointerReleased(object? sender, PointerReleasedEventArgs e)
  {
    if (e.InitialPressMouseButton != MouseButton.Right)
      return;

    var item = FindItem(e.Source);
    if (item?.DataContext is not IdeTreeItem { ContextAction: { } action } node)
      return;

    PanelTree.SelectedItem = node;
    var entry = new MenuItem { Header = action.Label };
    entry.Click += (_, _) => action.Execute();
    var menu = new ContextMenu();
    menu.Items.Add(entry);
    menu.Closed += (_, _) => item.ContextMenu = null;
    item.ContextMenu = menu;
    e.Handled = true;
    menu.Open(item);
  }

  /// <summary>Finds the tree row containing an input event's source.</summary>
  /// <param name="source">The element that received the original input.</param>
  /// <returns>The containing tree row, if any.</returns>
  private static TreeViewItem? FindItem(object? source) =>
    source as TreeViewItem ?? (source as Visual)?.FindAncestorOfType<TreeViewItem>();
}
