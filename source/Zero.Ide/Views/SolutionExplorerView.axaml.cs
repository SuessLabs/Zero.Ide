// Copyright Xeno Innovations, Inc. 2026
// See the LICENSE file in the project root for more information.

using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using Zero.Ide.Models;
using Zero.Ide.ViewModels;

namespace Zero.Ide.Views;

public partial class SolutionExplorerView : UserControl
{
  public SolutionExplorerView()
  {
    InitializeComponent();
    WorkspaceTree.AddHandler(PointerPressedEvent, OnTreePointerPressed, RoutingStrategies.Tunnel);
  }

  /// <summary>Selects the item under a right click before the context menu resolves its command parameter.</summary>
  /// <param name="sender">The workspace tree receiving the pointer event.</param>
  /// <param name="e">The pointer event identifying the clicked visual and mouse button.</param>
  private void OnTreePointerPressed(object? sender, PointerPressedEventArgs e)
  {
    if (!e.GetCurrentPoint(WorkspaceTree).Properties.IsRightButtonPressed) return;
    var visual = e.Source as Avalonia.Visual;
    while (visual is not null && visual != WorkspaceTree)
    {
      if (visual is TreeViewItem item)
      {
        WorkspaceTree.SelectedItem = item.DataContext;
        return;
      }

      visual = visual.GetVisualParent();
    }

    WorkspaceTree.SelectedItem = null;
  }

  private void OnItemDoubleTapped(object? sender, TappedEventArgs e)
  {
    if (DataContext is SolutionExplorerViewModel model && WorkspaceTree.SelectedItem is WorkspaceNode node && model.CmdOpenItem.CanExecute(node))
      model.CmdOpenItem.Execute(node);
  }
}
