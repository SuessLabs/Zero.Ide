// Copyright Xeno Innovations, Inc. 2026
// See the LICENSE file in the project root for more information.

using System.IO;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using Zero.Ide.ViewModels.Dialogs;

namespace Zero.Ide.Views.Dialogs;

/// <summary>Displays the template picker and project settings.</summary>
public partial class NewProjectDialogView : UserControl
{
  /// <summary>Loads the wizard layout.</summary>
  public NewProjectDialogView() => InitializeComponent();

  /// <summary>Uses the dialog as the owner of the native location picker.</summary>
  /// <param name="sender">The Browse button.</param>
  /// <param name="e">The routed click event.</param>
  private async void BrowseAsync(object? sender, RoutedEventArgs e)
  {
    if (DataContext is NewProjectDialogViewModel model && TopLevel.GetTopLevel(this) is { } window)
    {
      var folders = await window.StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions
      {
        Title = "Choose a location for your solution",
        SuggestedStartLocation = Directory.Exists(model.Location)
          ? await window.StorageProvider.TryGetFolderFromPathAsync(model.Location)
          : null,
      });

      if (folders.Count > 0 && folders[0].TryGetLocalPath() is { } path)
        model.Location = path;
    }
  }
}
