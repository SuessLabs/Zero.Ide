// Copyright Xeno Innovations, Inc. 2026
// See the LICENSE file in the project root for more information.

using System;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using Zero.Ide.ViewModels.Options;

namespace Zero.Ide.Views.Options;

/// <summary>Displays the IDE options tree and selected settings page.</summary>
public partial class OptionsDialogView : UserControl
{
  /// <summary>Loads the options dialog controls.</summary>
  public OptionsDialogView()
  {
    InitializeComponent();
  }

  /// <summary>Opens the picker requested by an add-in on the Options window.</summary>
  /// <param name="sender">Button bound to the option field.</param>
  /// <param name="e">Button click event.</param>
  private async void BrowseAsync(object? sender, RoutedEventArgs e)
  {
    if (sender is not Control { DataContext: AddinOptionField field } ||
        DataContext is not OptionsDialogViewModel dialog || TopLevel.GetTopLevel(this) is not { } owner)
      return;

    await dialog.BrowseAsync(field, async () =>
    {
      var title = field.Definition.Label;
      IStorageItem? item;

      if (field.Definition.FilePatterns is { } patterns)
      {
        var files = await owner.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
          Title = title,
          FileTypeFilter = [new FilePickerFileType(title) { Patterns = patterns }, FilePickerFileTypes.All],
        });

        item = files.Count > 0 ? files[0] : null;
      }
      else
      {
        var folders = await owner.StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions { Title = title });
        item = folders.Count > 0 ? folders[0] : null;
      }

      if (item is null)
        return null;

      return item.TryGetLocalPath() ?? throw new InvalidOperationException("Select a local path.");
    });
  }

  /// <summary>Opens the HTTPS download link supplied by an add-in option.</summary>
  /// <param name="sender">The event source.</param>
  /// <param name="e">The routed event data.</param>
  private async void DownloadAsync(object? sender, RoutedEventArgs e)
  {
    if (sender is Control { DataContext: AddinOptionField field } &&
        field.Definition.DownloadUri is { Scheme: "https" } uri && TopLevel.GetTopLevel(this) is { } owner)
    {
      await owner.Launcher.LaunchUriAsync(uri);
    }
  }
}
