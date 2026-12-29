// Copyright Xeno Innovations, Inc. 2026
// See the LICENSE file in the project root for more information.

using Avalonia.Controls;

namespace Zero.Ide.Views;

public partial class ProjectPropertiesView : UserControl
{
  public ProjectPropertiesView() => InitializeComponent();

  /// <summary>Scrolls to the top when the displayed properties page changes.</summary>
  /// <param name="sender">The content control hosting the selected page.</param>
  /// <param name="e">The change notification identifying the affected property.</param>
  private void OnPageChanged(object? sender, Avalonia.AvaloniaPropertyChangedEventArgs e)
  {
    if (e.Property == ContentControl.ContentProperty)
      PageScroll.ScrollToHome();
  }
}
