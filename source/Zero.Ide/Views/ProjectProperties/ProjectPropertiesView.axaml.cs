// Copyright Xeno Innovations, Inc. 2026
// See the LICENSE file in the project root for more information.

using Avalonia.Controls;

namespace Zero.Ide.Views.ProjectProperties;

/// <summary>Displays the project category tree and active properties page.</summary>
public partial class ProjectPropertiesView : UserControl
{
  /// <summary>Loads the project properties layout.</summary>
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
