// Copyright Xeno Innovations, Inc. 2026
// See the LICENSE file in the project root for more information.

using System;
using System.IO;
using System.Threading.Tasks;
using Avalonia.Platform.Storage;
using Zero.Ide.Docking;
using Zero.Ide.Models;

namespace Zero.Ide.ViewModels;

public partial class MainWindowViewModel
{
  /// <summary>Renames a workspace file and retargets its open document while preserving unsaved edits and undo history.</summary>
  /// <param name="node">The real workspace file selected for renaming.</param>
  /// <param name="requestedName">The filename entered inline, or null to prompt with the modal rename dialog.</param>
  /// <returns>A task that completes after renaming, cancellation, or reporting a failure.</returns>
  public async Task RenameWorkspaceFileAsync(WorkspaceNode node, string? requestedName = null)
  {
    if (IsBusy || IsDebugging || node.IsDirectory || node.IsPlaceholder)
      return;

    IsBusy = true;

    try
    {
      var name = requestedName ?? await _dialogs.RenameFileAsync(node.Name);

      if (name is null || name == node.Name)
        return;

      if (string.IsNullOrWhiteSpace(name) || name is "." or ".." ||
          name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 || name.Contains('/') || name.Contains('\\'))
      {
        throw new InvalidOperationException("Enter a filename without directory separators or invalid characters.");
      }

      var oldPath = Path.GetFullPath(node.Path);
      var newPath = Path.Combine(Path.GetDirectoryName(oldPath)!, name);
      var comparison = OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;

      EditorDocument? renamedDocument = null;
      foreach (var document in Documents)
      {
        var path = document.File?.TryGetLocalPath();
        if (string.Equals(path, oldPath, comparison))
          renamedDocument = document;
        else if (string.Equals(path, newPath, comparison))
          throw new InvalidOperationException("The destination filename is already open in the editor.");
      }

      File.Move(oldPath, newPath); // Never overwrite another file.
      if (renamedDocument is not null)
      {
        IStorageFile? renamedFile;
        try
        {
          renamedFile = await _dialogs.GetLocalFileAsync(newPath)
            ?? throw new IOException("The renamed file could not be opened. The rename will be reverted.");
        }
        catch
        {
          File.Move(newPath, oldPath);
          throw;
        }

        renamedDocument.File = renamedFile;
        renamedDocument.Editor.Rename(name);
      }

      node.UpdateFilePath(newPath);
      Status = $"Renamed to {name}";
    }
    catch (Exception ex)
    {
      await _dialogs.ShowMessageAsync("Unable to rename workspace file", ex.Message);
    }
    finally
    {
      IsBusy = false;
    }
  }

  /// <summary>Reveals a workspace file in the native file manager and reports launch failures through the editor dialog service.</summary>
  /// <param name="path">The fully qualified path of the selected workspace file.</param>
  /// <returns>A task that completes after launching the file manager or reporting a failure.</returns>
  private async Task RevealWorkspaceFileAsync(string path)
  {
    if (IsBusy || IsDebugging)
      return;

    IsBusy = true;
    try
    {
      await _dialogs.ShowInFileExplorerAsync(path);
    }
    catch (Exception ex)
    {
      await _dialogs.ShowMessageAsync("Unable to open file explorer", ex.Message);
    }
    finally
    {
      IsBusy = false;
    }
  }
}
