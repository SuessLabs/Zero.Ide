// Copyright Xeno Innovations, Inc. 2026
// See the LICENSE file in the project root for more information.

using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using Zero.Ide.Docking;
using Zero.Ide.Services.Editor;

namespace Zero.Ide.ViewModels;

/// <summary>Checks open files for external edits or deletion and coordinates reloading, keeping unsaved changes or saving a separate copy.</summary>
public partial class MainWindowViewModel
{
  private bool _checkingFiles;

  /// <summary>Checks file metadata periodically and verifies contents after returning to the IDE.</summary>
  /// <param name="force">Check hashes even when timestamps and sizes are unchanged.</param>
  internal async Task CheckExternalChangesAsync(bool force = false)
  {
    if (_sessions == null || _disposed || _checkingFiles || IsBusy || IsDebugging)
      return;

    _checkingFiles = true;
    try
    {
      foreach (var tab in new List<EditorDocument>(Documents))
      {
        if (_disposed || IsBusy || IsDebugging)
          break;

        if (!Documents.Contains(tab) || tab.File == null || tab.Editor.LocalFilePath is not { } path)
          continue;

        try
        {
          await CheckFileAsync(tab, path, force);
        }
        catch (Exception ex)
        {
          Status = $"Unable to check {path}: {ex.Message}";
        }
      }
    }
    finally
    {
      _checkingFiles = false;
    }
  }

  /// <summary>Reloads clean files and protects unsaved edits unless the user chooses Reload.</summary>
  /// <param name="tab">Document to compare with storage.</param>
  /// <param name="path">Original local path.</param>
  /// <param name="force">Bypass the metadata cache.</param>
  private async Task CheckFileAsync(EditorDocument tab, string path, bool force)
  {
    var file = tab.File!;
    var baseline = tab.SavedContentsHash;
    var stamp = await Task.Run(() =>
    {
      var info = new FileInfo(path);
      return info.Exists ? (info.LastWriteTimeUtc, info.Length) : (DateTime.MinValue, -1L);
    });

    bool Current() => !_disposed && !IsBusy && !IsDebugging && Documents.Contains(tab) &&
      tab.File == file && tab.SavedContentsHash == baseline;

    if (!Current() || (!force && stamp == tab.DiskStamp))
      return;

    if (stamp.Item2 < 0)
    {
      if (tab.DiskStamp != stamp)
      {
        tab.DiskStamp = stamp;
        tab.Editor.RequireSave();
        Status = $"{path} was removed or moved. Use Save As to keep the open text.";
      }

      return;
    }

    var snapshot = await EditorFile.ReadAsync(file);
    if (!Current())
      return;

    var editor = tab.Editor;
    var missing = tab.DiskStamp?.Length == -1;
    tab.DiskStamp = stamp;
    if (snapshot.ContentsHash.AsSpan().SequenceEqual(baseline))
    {
      tab.DeclinedHash = null;
      if (missing)
        editor.MarkSaved(file.Name, editor.SavedText);

      return;
    }

    if (snapshot.Text == editor.Text)
    {
      editor.MarkSaved(file.Name, snapshot.Text);
    }
    else
    {
      if (snapshot.ContentsHash.AsSpan().SequenceEqual(tab.DeclinedHash))
        return;

      if (editor.IsModified)
      {
        var previous = editor.Text;
        IsBusy = true;
        bool reload;
        try
        {
          reload = await _dialogs.ConfirmReloadAsync(path);
        }
        finally
        {
          IsBusy = false;
        }

        if (!Current() || previous != editor.Text)
          return;

        if (!reload)
        {
          tab.DeclinedHash = snapshot.ContentsHash;
          Status = $"Kept local edits to {file.Name}. Use Save As to save a copy.";
          return;
        }

        // The writer may have saved another version while the prompt was open.
        tab.DiskStamp = null;
        var latest = await EditorFile.ReadAsync(file);
        if (!Current() || previous != editor.Text || !latest.ContentsHash.AsSpan().SequenceEqual(snapshot.ContentsHash))
          return;
      }

      var position = editor.Position;
      var bookmarks = editor.BookmarkLines();
      var lines = new List<int>();
      foreach (var anchor in editor.Breakpoints)
        if (!anchor.IsDeleted)
          lines.Add(anchor.Line);

      editor.Load(snapshot.Text, file.Name);
      editor.RestoreBookmarks(bookmarks);
      foreach (var line in lines)
        if (line <= editor.Document.LineCount)
          editor.ToggleBreakpoint(line);

      editor.RestorePosition(position);
      Status = $"Reloaded {file.Name} after an external change.";
    }

    tab.DeclinedHash = null;
    tab.FileEncoding = snapshot.Encoding;
    tab.SavedContentsHash = snapshot.ContentsHash;
  }
}
