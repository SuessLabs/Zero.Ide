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

/// <summary>Describes a new unsaved document or a file already written into a project.</summary>
/// <param name="Name">Filename shown in the editor.</param>
/// <param name="Content">Initial text for an unsaved document.</param>
/// <param name="Path">Absolute path if the file was added to a project.</param>
public sealed record NewFileResult(string Name, string Content, string? Path = null);

public interface IEditorDialogService
{
  void CloseWindow();

  Task<bool> ConfirmDeleteAsync(string path, string projectName, bool hasUnsavedChanges);

  /// <summary>Confirms permanent recursive deletion of a physical directory.</summary>
  /// <param name="path">Full directory path.</param>
  /// <param name="hasUnsavedChanges">Whether deletion discards edits in open tabs.</param>
  Task<bool> ConfirmDeleteFolderAsync(string path, bool hasUnsavedChanges);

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

  /// <summary>Selects existing local files of the project's registered types.</summary>
  Task<IReadOnlyList<string>> SelectProjectFilesAsync(string directory, IReadOnlyList<string> extensions);

  Task ShowAboutAsync();

  /// <summary>Reveals a local file in the platform's file manager, opening its parent folder when selection is unsupported.</summary>
  /// <param name="path">The fully qualified path of the file to reveal.</param>
  /// <returns>A task that completes once the file manager has been launched.</returns>
  Task ShowInFileExplorerAsync(string path);

  Task ShowMessageAsync(string title, string message);

  /// <summary>Chooses a file template and optionally adds its output to a project.</summary>
  /// <param name="projectPath">Selected project manifest, or null for a standalone file.</param>
  /// <param name="solutionPath">Open solution used to expand template variables.</param>
  /// <param name="suggestedName">Unique initial name without a suffix.</param>
  Task<NewFileResult?> ShowNewFileAsync(string? projectPath, string? solutionPath, string suggestedName);

  /// <summary>Shows the new project wizard and returns the created solution path, or null on cancellation.</summary>
  Task<string?> ShowNewProjectAsync();

  Task ShowOptionsAsync();

  Task ShowOptionsAsync(string categoryKey) => ShowOptionsAsync();
}
