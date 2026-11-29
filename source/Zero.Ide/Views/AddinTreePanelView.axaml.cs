// Copyright Xeno Innovations, Inc. 2026
// See the LICENSE file in the project root for more information.

using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.VisualTree;
using Zero.Ide.Extensibility;

namespace Zero.Ide.Views;

/// <summary>Displays an add-in's hierarchy and opens the item that was double-clicked.</summary>
internal partial class AddinTreePanelView : UserControl
{
  /// <summary>Creates the add-in tree view.</summary>
  public AddinTreePanelView() => InitializeComponent();

  /// <summary>Opens a leaf item without treating clicks on empty space as item actions.</summary>
  /// <param name="sender">The tree receiving the gesture.</param>
  /// <param name="e">The gesture identifying the clicked element.</param>
  private void OnItemDoubleTapped(object? sender, TappedEventArgs e)
  {
    var source = e.Source as Visual;
    var item = source as TreeViewItem ?? source?.FindAncestorOfType<TreeViewItem>();
    if (item?.DataContext is IdeTreeItem { Open: { } open })
    {
      e.Handled = true;
      open();
    }
  }
}
