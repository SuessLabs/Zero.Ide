// Copyright Xeno Innovations, Inc. 2026
// See the LICENSE file in the project root for more information.

using Avalonia.Controls;
using Avalonia.Input;
using Zero.Ide.ViewModels;

namespace Zero.Ide.Views;

/// <summary>Displays compiler diagnostics in a dockable list.</summary>
public partial class ErrorListView : UserControl
{
  /// <summary>Creates the Error List.</summary>
  public ErrorListView() => InitializeComponent();

  /// <summary>Opens the source for the specific row under the pointer.</summary>
  /// <param name="sender">The tapped row.</param>
  /// <param name="e">The double tap gesture.</param>
  private async void OnDoubleTappedAsync(object? sender, TappedEventArgs e)
  {
    if (sender is Control { DataContext: DiagnosticRow row } && DataContext is ErrorListViewModel list)
    {
      e.Handled = true;
      list.Selected = row;
      await list.NavigateAsync();
    }
  }
}
