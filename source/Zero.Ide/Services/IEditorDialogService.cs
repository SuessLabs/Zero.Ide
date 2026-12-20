// Copyright Xeno Innovations, Inc. 2026
// See the LICENSE file in the project root for more information.

using System.Collections.Generic;
using System.Threading.Tasks;
using Avalonia.Platform.Storage;

namespace Zero.Ide.Services;

public enum SaveChangesChoice
{
  Cancel,
  Save,
  Discard,
}

public interface IEditorDialogService
{
  Task<string?> BrowseCompilerAsync();

  void CloseWindow();

  Task<SaveChangesChoice> ConfirmSaveAsync(string fileName);

  Task<bool> ConfirmUpdateAsync(string currentVersion, string latestVersion);

  Task<IStorageFile?> GetLocalFileAsync(string path);

  Task<IStorageFile?> OpenFileAsync();

  Task<IReadOnlyList<IStorageFile>> OpenFilesAsync();

  Task<string?> OpenFolderAsync();

  Task<IStorageFile?> OpenProjectOrSolutionAsync();

  /// <summary>Prompts for a replacement filename using a modal Prism dialog.</summary>
  /// <param name="fileName">The current filename, including its extension.</param>
  /// <returns>The entered filename, or null when canceled.</returns>
  Task<string?> RenameFileAsync(string fileName);

  Task<IStorageFile?> SaveFileAsync(string suggestedName);

  /// <summary>Prompts for a local Zero solution file to save.</summary>
  /// <param name="suggestedName">The proposed solution filename.</param>
  /// <param name="directory">The directory to show when the picker opens.</param>
  /// <returns>The selected file, or null if canceled.</returns>
  Task<IStorageFile?> SaveSolutionFileAsync(string suggestedName, string directory);

  Task ShowAboutAsync();

  /// <summary>Reveals a local file in the platform's file manager, opening its parent folder when selection is unsupported.</summary>
  /// <param name="path">The fully qualified path of the file to reveal.</param>
  /// <returns>A task that completes once the file manager has been launched.</returns>
  Task ShowInFileExplorerAsync(string path);

  Task ShowMessageAsync(string title, string message);

  /// <summary>Shows the new project wizard and returns the created solution path, or null on cancellation.</summary>
  Task<string?> ShowNewProjectAsync();

  Task ShowOptionsAsync();

  Task ShowOptionsAsync(string categoryKey) => ShowOptionsAsync();
}
