// Copyright Xeno Innovations, Inc. 2026
// See the LICENSE file in the project root for more information.

using System.Collections.Generic;
using System.Threading.Tasks;
using Avalonia.Platform.Storage;

namespace Zero.Ide.Services.Dialogs;

/// <summary>Presents file pickers, editor prompts and workspace dialogs on behalf of the shell.</summary>
public interface IEditorDialogService
{
  /// <summary>Requests closure of the main IDE window.</summary>
  void CloseWindow();

  /// <summary>Asks before deleting a project file from disk.</summary>
  /// <param name="path">Local file path.</param>
  /// <param name="projectName">Display name of the project losing the file.</param>
  /// <param name="hasUnsavedChanges">Whether the prompt should warn about losing edits.</param>
  /// <returns>True only when the user confirms permanent deletion.</returns>
  Task<bool> ConfirmDeleteAsync(string path, string projectName, bool hasUnsavedChanges);

  /// <summary>Confirms permanent recursive deletion of a physical directory.</summary>
  /// <param name="path">Full directory path.</param>
  /// <param name="hasUnsavedChanges">Whether deletion discards edits in open tabs.</param>
  /// <returns>True only when the user confirms deletion of the entire folder.</returns>
  Task<bool> ConfirmDeleteFolderAsync(string path, bool hasUnsavedChanges);

  /// <summary>Offers to recover, discard or defer an abandoned set of edits.</summary>
  /// <param name="files">Names of unsaved documents in the journal.</param>
  /// <returns>True to recover, false to discard or null to defer.</returns>
  Task<bool?> ConfirmRecoveryAsync(string files);

  /// <summary>Asks whether to replace a dirty buffer with its new disk version.</summary>
  /// <param name="path">Full path of the conflicting file.</param>
  Task<bool> ConfirmReloadAsync(string path);

  /// <summary>Asks how to handle unsaved edits before continuing.</summary>
  /// <param name="fileName">Document name displayed in the prompt.</param>
  /// <returns>The user's save, discard or cancel decision.</returns>
  Task<SaveChangesChoice> ConfirmSaveAsync(string fileName);

  /// <summary>Asks whether to download and install the available update.</summary>
  /// <param name="currentVersion">Version of the running IDE.</param>
  /// <param name="latestVersion">Version offered for installation.</param>
  /// <returns>True if the user accepts the update.</returns>
  Task<bool> ConfirmUpdateAsync(string currentVersion, string latestVersion);

  /// <summary>Resolves a local file through the platform storage provider.</summary>
  /// <param name="path">Local file path.</param>
  /// <returns>The storage file, or null when it cannot be resolved.</returns>
  Task<IStorageFile?> GetLocalFileAsync(string path);

  /// <summary>Prompts for a file to open.</summary>
  /// <returns>The first selected file, or null on cancellation.</returns>
  Task<IStorageFile?> OpenFileAsync();

  /// <summary>Prompts for one or more files to open.</summary>
  /// <returns>The selected files, or an empty list on cancellation.</returns>
  Task<IReadOnlyList<IStorageFile>> OpenFilesAsync();

  /// <summary>Prompts for a workspace directory.</summary>
  /// <returns>The selected local folder path, or null on cancellation.</returns>
  Task<string?> OpenFolderAsync();

  /// <summary>Prompts for a registered project or solution.</summary>
  /// <returns>The selected manifest, or null on cancellation.</returns>
  Task<IStorageFile?> OpenProjectOrSolutionAsync();

  /// <summary>Prompts for a replacement filename using a modal Prism dialog.</summary>
  /// <param name="fileName">The current filename, including its extension.</param>
  /// <returns>The entered filename, or null when canceled.</returns>
  Task<string?> RenameFileAsync(string fileName);

  /// <summary>Prompts for a replacement identifier before previewing the affected files.</summary>
  /// <param name="name">Current symbol name without language delimiters.</param>
  Task<string?> RenameSymbolAsync(string name);

  /// <summary>Prompts for a destination for the active document.</summary>
  /// <param name="suggestedName">Proposed file name for the save picker.</param>
  /// <returns>The destination file, or null on cancellation.</returns>
  Task<IStorageFile?> SaveFileAsync(string suggestedName);

  /// <summary>Prompts for a local Zero solution file to save.</summary>
  /// <param name="suggestedName">The proposed solution filename.</param>
  /// <param name="directory">The directory to show when the picker opens.</param>
  /// <returns>The selected file, or null if canceled.</returns>
  Task<IStorageFile?> SaveSolutionFileAsync(string suggestedName, string directory);

  /// <summary>Selects existing local files of the project's registered types.</summary>
  /// <param name="directory">Directory initially displayed in the picker.</param>
  /// <param name="extensions">File suffixes supported by the project.</param>
  /// <returns>The selected local file paths, or an empty list on cancellation.</returns>
  Task<IReadOnlyList<string>> SelectProjectFilesAsync(string directory, IReadOnlyList<string> extensions);

  /// <summary>Displays IDE and compiler version information.</summary>
  /// <returns>A task that completes when the About dialog closes.</returns>
  Task ShowAboutAsync();

  /// <summary>Reveals a local file in the platform's file manager, opening its parent folder when selection is unsupported.</summary>
  /// <param name="path">The fully qualified path of the file to reveal.</param>
  /// <returns>A task that completes once the file manager has been launched.</returns>
  Task ShowInFileExplorerAsync(string path);

  /// <summary>Displays a message in a modal dialog.</summary>
  /// <param name="title">Caption of the message dialog.</param>
  /// <param name="message">Text to display.</param>
  /// <returns>A task that completes when the message is dismissed.</returns>
  Task ShowMessageAsync(string title, string message);

  /// <summary>Chooses a file template and optionally adds its output to a project.</summary>
  /// <param name="projectPath">Selected project manifest, or null for a standalone file.</param>
  /// <param name="solutionPath">Open solution used to expand template variables.</param>
  /// <param name="suggestedName">Unique initial name without a suffix.</param>
  /// <returns>The new document details, or null on cancellation.</returns>
  Task<NewFileResult?> ShowNewFileAsync(string? projectPath, string? solutionPath, string suggestedName);

  /// <summary>Shows the new project wizard and returns the created solution path, or null on cancellation.</summary>
  /// <returns>The created solution path, or null on cancellation.</returns>
  Task<string?> ShowNewProjectAsync();

  /// <summary>Opens the IDE preferences dialog.</summary>
  /// <returns>A task that completes when the dialog closes.</returns>
  Task ShowOptionsAsync();

  /// <summary>Opens IDE preferences with the requested category selected when supported.</summary>
  /// <param name="categoryKey">Key of the initial preferences category.</param>
  /// <returns>A task that completes when the dialog closes.</returns>
  Task ShowOptionsAsync(string categoryKey) => ShowOptionsAsync();
}
