// Copyright Xeno Innovations, Inc. 2026
// See the LICENSE file in the project root for more information.

using Avalonia.Controls;
using Avalonia.Input;
using Zero.Ide.Services.Editor;
using Zero.Ide.ViewModels;

namespace Zero.Ide.Views;

/// <summary>Displays navigable matches and replacement previews.</summary>
public partial class FindResultsView : UserControl
{
  /// <summary>Creates the bottom results tool.</summary>
  public FindResultsView() => InitializeComponent();

  /// <summary>Selects the matched span in its document.</summary>
  /// <param name="sender">The activated result row.</param>
  /// <param name="e">Pointer gesture.</param>
  private async void OnDoubleTappedAsync(object? sender, TappedEventArgs e)
  {
    if (sender is Control { DataContext: SearchHit hit } && DataContext is FindResultsViewModel results)
    {
      e.Handled = true;
      await results.OpenAsync(hit);
    }
  }
}
