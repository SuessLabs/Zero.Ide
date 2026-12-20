// Copyright Xeno Innovations, Inc. 2026
// See the LICENSE file in the project root for more information.

using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using Zero.Ide.ViewModels.Options;

namespace Zero.Ide.Views;

public partial class OptionsDialogView : UserControl
{
  public OptionsDialogView()
  {
    InitializeComponent();
  }

  private async void BrowseFolderAsync(object? sender, RoutedEventArgs e)
  {
    if (sender is Control { DataContext: AddinOptionField field } && TopLevel.GetTopLevel(this) is { } owner)
    {
      var folders = await owner.StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions { Title = field.Definition.Label });
      if (folders.Count > 0 && folders[0].TryGetLocalPath() is { } path)
        field.Value = path;
    }
  }

  private async void DownloadAsync(object? sender, RoutedEventArgs e)
  {
    if (sender is Control { DataContext: AddinOptionField field } &&
        field.Definition.DownloadUri is { Scheme: "https" } uri && TopLevel.GetTopLevel(this) is { } owner)
    {
      await owner.Launcher.LaunchUriAsync(uri);
    }
  }
}
