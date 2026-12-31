// Copyright Xeno Innovations, Inc. 2026
// See the LICENSE file in the project root for more information.

using System;
using System.ComponentModel;
using System.Text;
using System.Threading.Tasks;
using Avalonia.Platform.Storage;
using Dock.Model.Mvvm.Controls;
using Zero.Ide.Services.Editor;
using Zero.Ide.ViewModels.Editor;

namespace Zero.Ide.Docking;

/// <summary>Tracks a docked editor's file, title, and unsaved changes.</summary>
public sealed class EditorDocument : Document, IDisposable
{
  public const string ModifiedSuffix = "*";
  private IStorageFile? _file;

  /// <summary>Creates a document tab and subscribes to changes in its editor.</summary>
  /// <param name="editor">The editor owned by the new tab.</param>
  public EditorDocument(EditorViewModel editor)
  {
    Id = Guid.NewGuid().ToString("N");
    Editor = editor;
    CanClose = true;
    CanFloat = true;
    CanPin = false;

    Editor.PropertyChanged += OnEditorChanged;

    UpdateTitle();
  }

  public string DisplayTitle => Title + (IsModified ? ModifiedSuffix : string.Empty);

  public EditorViewModel Editor { get; }

  public IStorageFile? File
  {
    get => _file;
    set
    {
      DiskStamp = null;
      DeclinedHash = null;
      _file = value;
      Editor.LocalFilePath = value?.TryGetLocalPath();
    }
  }

  /// <summary>Gets or sets the version the user opted to keep separate from local edits.</summary>
  internal byte[]? DeclinedHash { get; set; }

  /// <summary>Gets or sets the last inspected disk version.</summary>
  internal (DateTime Time, long Length)? DiskStamp { get; set; }

  internal Encoding FileEncoding { get; set; } = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false);

  internal byte[]? SavedContentsHash { get; set; }

  /// <summary>Unsubscribes from editor notifications and disposes the editor.</summary>
  public void Dispose()
  {
    Editor.PropertyChanged -= OnEditorChanged;
    Editor.Dispose();
  }

  /// <summary>Refreshes a clean editor after another tab saves the same file.</summary>
  /// <returns>A task that completes after reloading or detecting intervening edits.</returns>
  internal async Task ReloadIfCleanAsync()
  {
    if (Editor.IsModified || File is not { } file)
      return;

    var revision = Editor.Revision;
    var baseline = SavedContentsHash;
    var snapshot = await EditorFile.ReadAsync(file);

    if (!ReferenceEquals(File, file) || !ReferenceEquals(SavedContentsHash, baseline) ||
        Editor.IsModified || Editor.Revision != revision)
      return;

    FileEncoding = snapshot.Encoding;
    SavedContentsHash = snapshot.ContentsHash;
    if (Editor.Text != snapshot.Text)
      Editor.Load(snapshot.Text, file.Name);
  }

  /// <summary>Refreshes the tab title when the file name or modification state changes.</summary>
  /// <param name="sender">The editor that raised the notification.</param>
  /// <param name="e">The notification identifying the changed property.</param>
  private void OnEditorChanged(object? sender, PropertyChangedEventArgs e)
  {
    if (e.PropertyName is nameof(EditorViewModel.FileName) or nameof(EditorViewModel.IsModified))
      UpdateTitle();
  }

  /// <summary>Copies the editor's file name and modification state to the tab.</summary>
  private void UpdateTitle()
  {
    IsModified = Editor.IsModified;

    // Dock renders its own modified suffix beside Title; keep the base name unadorned.
    Title = Editor.FileName;
    OnPropertyChanged(nameof(DisplayTitle));
  }
}
