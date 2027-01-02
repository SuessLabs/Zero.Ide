// Copyright Xeno Innovations, Inc. 2026
// See the LICENSE file in the project root for more information.

using System.ComponentModel;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Threading;
using Zero.Ide.ViewModels;

namespace Zero.Ide.Views;

/// <summary>Focuses the shared query field after floating, docking or changing commands.</summary>
public partial class SearchView : UserControl
{
  private SearchViewModel? _model;

  /// <summary>Creates the search tool.</summary>
  public SearchView()
  {
    InitializeComponent();
    DataContextChanged += (_, _) => Connect(DataContext as SearchViewModel);
  }

  /// <inheritdoc />
  protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
  {
    base.OnAttachedToVisualTree(e);
    Connect(DataContext as SearchViewModel);
  }

  /// <inheritdoc />
  protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
  {
    Connect(null);
    base.OnDetachedFromVisualTree(e);
  }

  /// <summary>Tracks focus requests only while this view is in use.</summary>
  /// <param name="model">Current tool or null when detached.</param>
  private void Connect(SearchViewModel? model)
  {
    _model?.PropertyChanged -= OnChanged;
    _model = model;
    _model?.PropertyChanged += OnChanged;
    FocusQuery();
  }

  /// <summary>Waits for the active field to be visible before selecting it.</summary>
  private void FocusQuery() => Dispatcher.UIThread.Post(() =>
  {
    if (_model == null || !IsEffectivelyVisible)
      return;

    var box = _model.IsSearch ? QueryBox : LocationBox;
    box.Focus();
    box.SelectAll();
  }, DispatcherPriority.Loaded);

  /// <summary>Re-selects the query when another search command reuses the window.</summary>
  /// <param name="sender">Bound tool.</param>
  /// <param name="e">Changed property.</param>
  private void OnChanged(object? sender, PropertyChangedEventArgs e)
  {
    if (e.PropertyName == nameof(SearchViewModel.FocusVersion))
      FocusQuery();
  }

  /// <summary>Opens the chosen file.</summary>
  /// <param name="sender">The picker.</param>
  /// <param name="e">Double tap gesture.</param>
  private void OnFileDoubleTapped(object? sender, TappedEventArgs e) => _model?.CmdSubmit.Execute();

  /// <summary>Moves file selection without removing keyboard focus from the typed filter.</summary>
  /// <param name="sender">The location text box.</param>
  /// <param name="e">Key pressed in the picker.</param>
  private void OnLocationKeyDown(object? sender, KeyEventArgs e)
  {
    if (_model is not { IsFile: true, Files.Count: > 0 } || e.Key is not (Key.Up or Key.Down))
      return;

    var index = FileList.SelectedIndex + (e.Key == Key.Up ? -1 : 1);
    FileList.SelectedIndex = System.Math.Clamp(index, 0, _model.Files.Count - 1);
    FileList.ScrollIntoView(FileList.SelectedIndex);
    e.Handled = true;
  }
}
