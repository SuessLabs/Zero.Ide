// Copyright Xeno Innovations, Inc. 2026
// See the LICENSE file in the project root for more information.

using Avalonia;
using Avalonia.Controls;
using Avalonia.Data;
using Avalonia.Media;
using Zero.Ide.Docking;

namespace Zero.Ide.Views.Addins;

/// <summary>Displays selectable add-in output in a scrollable dock view.</summary>
internal sealed class AddinTextPanelView : ScrollViewer
{
  /// <summary>Creates the panel's output view and binds it to the host-owned dock model.</summary>
  public AddinTextPanelView()
  {
    var text = new SelectableTextBlock { Margin = new Thickness(8), TextWrapping = TextWrapping.Wrap };
    text.Bind(SelectableTextBlock.TextProperty, new Binding(nameof(AddinTextPanel.Text)));
    Content = text;
  }
}
