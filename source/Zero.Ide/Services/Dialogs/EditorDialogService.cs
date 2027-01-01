// Copyright Xeno Innovations, Inc. 2026
// See the LICENSE file in the project root for more information.

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Platform.Storage;
using Prism.Dialogs;
using Zero.Ide.Addins;
using Zero.Ide.Services.Workspace;
using Zero.Ide.ViewModels.Dialogs;
using Zero.Ide.ViewModels.Options;
using Zero.Ide.Views.Dialogs;
using Zero.Ide.Views.Editor;
using Zero.Ide.Views.Options;

namespace Zero.Ide.Services.Dialogs;

/// <summary>Presents Prism dialogs and storage pickers owned by the main IDE window.</summary>
public class EditorDialogService : IEditorDialogService
{
  /// <summary>Names the affirmative action for file recovery and reload prompts.</summary>
  public const string AcceptKey = "acceptLabel";

  /// <summary>Identifies a deletion confirmation in the editor dialog.</summary>
  public const string ConfirmDeleteKey = "confirmDelete";

  /// <summary>Identifies a save prompt in the editor dialog.</summary>
  public const string ConfirmSaveKey = "confirmSave";

  /// <summary>Identifies an update confirmation in the editor dialog.</summary>
  public const string ConfirmUpdateKey = "confirmUpdate";

  /// <summary>Names the negative action for file recovery and reload prompts.</summary>
  public const string DeclineKey = "declineLabel";

  /// <summary>The Prism parameter key carrying the initial filename and the confirmed replacement filename.</summary>
  public const string FileNameKey = "fileName";

  /// <summary>Identifies the message displayed by the dialog.</summary>
  public const string MessageKey = "message";

  /// <summary>The Prism parameter key that enables the filename entry mode in the shared editor dialog.</summary>
  public const string RenameKey = "rename";

  /// <summary>Identifies the dialog caption.</summary>
  public const string TitleKey = "title";

  private readonly AddinHost _addins;

  private readonly IDialogService _dialogService;

  /// <summary>Connects the dialog presenter to the IDE's registered file types.</summary>
  /// <param name="dialogService">Prism service used to show registered dialogs.</param>
  /// <param name="addins">Optional registry, defaulting to the IDE add-in host.</param>
  public EditorDialogService(IDialogService dialogService, AddinHost? addins = null)
  {
    _dialogService = dialogService;
    _addins = addins ?? AddinHost.Default;
  }

  /// <summary>Gets the main window that owns modal dialogs and file pickers.</summary>
  private static Window Owner =>
    (Application.Current?.ApplicationLifetime as IClassicDesktopStyleApplicationLifetime)?.MainWindow
    ?? throw new InvalidOperationException("The editor window is not available.");

  /// <inheritdoc />
  public void CloseWindow() => Owner.Close();

  /// <summary>Shows a confirmation dialog before permanently deleting a file from disk and removing it from the specified project.</summary>
  /// <remarks>
  ///   The confirmation message warns that other projects referencing the file will lose access to it
  ///   and, when applicable, that unsaved editor changes are discarded.
  /// </remarks>
  /// <param name="path">Full path of the file to delete.</param>
  /// <param name="projectName">Name of the project from which the file is removed.</param>
  /// <param name="hasUnsavedChanges">Indicates whether the editor has unsaved changes that would be discarded if deletion is confirmed.</param>
  /// <returns>True only when the user confirms deletion.</returns>
  public async Task<bool> ConfirmDeleteAsync(string path, string projectName, bool hasUnsavedChanges)
  {
    var message = $"Permanently delete this file from disk and remove it from {projectName}?\n\n{path}" +
      "\n\nOther projects that reference this file will lose access to it.";

    return await ConfirmDeletionAsync("Delete file", message, hasUnsavedChanges);
  }

  /// <inheritdoc />
  public Task<bool> ConfirmDeleteFolderAsync(string path, bool hasUnsavedChanges) =>
    ConfirmDeletionAsync("Delete folder",
      $"Permanently delete this folder and ALL its contents, including files not listed in the project?\n\n{path}" +
      "\n\nOpen tabs inside the folder will close. Other projects may lose access to these files.", hasUnsavedChanges);

  /// <inheritdoc />
  public async Task<bool?> ConfirmRecoveryAsync(string files) =>
    await AskFileActionAsync("Recover unsaved documents",
      $"Zero IDE closed unexpectedly. Restore these edits as unsaved tabs? No files will be overwritten.\n\n{files}",
      "Recover", "Discard") switch
    {
      ButtonResult.Yes => true,
      ButtonResult.No => false,
      _ => null,
    };

  /// <inheritdoc />
  public async Task<bool> ConfirmReloadAsync(string path) =>
    await AskFileActionAsync("File changed on disk",
      $"{path}\n\nThis file changed outside Zero IDE. Reloading discards your unsaved edits. Keep them to save a separate copy with Save As.",
      "Reload", "Keep edits") == ButtonResult.Yes;

  /// <inheritdoc />
  public async Task<SaveChangesChoice> ConfirmSaveAsync(string fileName)
  {
    var result = await ShowDialogAsync("Unsaved changes", $"Save changes to {fileName}?", true);
    return result.Result switch
    {
      ButtonResult.Yes => SaveChangesChoice.Save,
      ButtonResult.No => SaveChangesChoice.Discard,
      _ => SaveChangesChoice.Cancel,
    };
  }

  /// <inheritdoc />
  public async Task<bool> ConfirmUpdateAsync(string currentVersion, string latestVersion)
  {
    var result = await _dialogService.ShowDialogAsync(nameof(EditorDialogView), new DialogParameters
    {
      { TitleKey, "Update Zero IDE" },
      { MessageKey, $"Zero IDE {latestVersion} is available (current: {currentVersion}). Download and start the installer to update the IDE and bundled compiler? You will be prompted to save your work, then the IDE will close. Windows will ask for administrator permission." },
      { ConfirmUpdateKey, true },
      { KnownDialogParameters.WindowName, nameof(EditorDialogWindow) },
    });

    return result.Result == ButtonResult.Yes;
  }

  /// <inheritdoc />
  public async Task<IStorageFile?> GetLocalFileAsync(string path)
  {
    return await Owner.StorageProvider.TryGetFileFromPathAsync(path);
  }

  /// <inheritdoc />
  public async Task<IStorageFile?> OpenFileAsync()
  {
    var files = await OpenFilesAsync();
    return files.Count > 0 ? files[0] : null;
  }

  /// <inheritdoc />
  public async Task<IReadOnlyList<IStorageFile>> OpenFilesAsync()
  {
    return await Owner.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
    {
      Title = "Open solution, project, or source file",
      AllowMultiple = true,
      FileTypeFilter = FileFilters(includeProjects: true),
    });
  }

  /// <inheritdoc />
  public async Task<string?> OpenFolderAsync()
  {
    var folders = await Owner.StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions
    {
      Title = "Open workspace folder",
      AllowMultiple = false,
    });

    if (folders.Count == 0)
      return null;

    return folders[0].TryGetLocalPath()
      ?? throw new InvalidOperationException("Select a local workspace folder.");
  }

  /// <inheritdoc />
  public async Task<IStorageFile?> OpenProjectOrSolutionAsync()
  {
    var files = await Owner.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
    {
      Title = "Open solution or project",
      FileTypeFilter = [new FilePickerFileType("Solutions and projects")
      {
        Patterns = _addins.Workspaces.ManifestPatterns,
      }],
    });

    return files.Count > 0 ? files[0] : null;
  }

  /// <summary>Prompts for a new filename using the shared Prism editor dialog.</summary>
  /// <param name="fileName">The filename to prepopulate, including its extension.</param>
  /// <returns>The entered filename on confirmation, or null when canceled.</returns>
  public Task<string?> RenameFileAsync(string fileName) =>
    PromptRenameAsync("Rename file", "Enter a new filename, including its extension:", fileName);

  /// <inheritdoc />
  public Task<string?> RenameSymbolAsync(string name) =>
    PromptRenameAsync("Rename symbol", $"New name for '{name}' (preview changes before applying)", name);

  /// <inheritdoc />
  public Task<IStorageFile?> SaveFileAsync(string suggestedName)
  {
    return Owner.StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
    {
      Title = "Save source file",
      SuggestedFileName = suggestedName,
      ShowOverwritePrompt = true,
      FileTypeChoices = FileFilters(includeProjects: false),
    });
  }

  /// <inheritdoc />
  public async Task<IStorageFile?> SaveSolutionFileAsync(string suggestedName, string directory)
  {
    var storage = Owner.StorageProvider;
    return await storage.SaveFilePickerAsync(new FilePickerSaveOptions
    {
      Title = "Save solution",
      SuggestedFileName = suggestedName,
      SuggestedStartLocation = await storage.TryGetFolderFromPathAsync(directory),
      DefaultExtension = ProjectWorkspaceLoader.SolutionExtension.TrimStart('.'),
      ShowOverwritePrompt = true,
      FileTypeChoices = [new FilePickerFileType("Zero solution") { Patterns = ["*" + ProjectWorkspaceLoader.SolutionExtension] }],
    });
  }

  /// <inheritdoc />
  public async Task<IReadOnlyList<string>> SelectProjectFilesAsync(string directory, IReadOnlyList<string> extensions)
  {
    var storage = Owner.StorageProvider;
    var patterns = new List<string>();
    foreach (var extension in extensions)
      patterns.Add("*" + extension);

    var files = await storage.OpenFilePickerAsync(new FilePickerOpenOptions
    {
      Title = "Add Existing File",
      AllowMultiple = true,
      SuggestedStartLocation = await storage.TryGetFolderFromPathAsync(directory),
      FileTypeFilter = [new FilePickerFileType("Project files") { Patterns = patterns }],
    });

    var paths = new List<string>();
    foreach (var file in files)
    {
      using (file)
        paths.Add(file.TryGetLocalPath() ?? throw new IOException("Select local files to add to the project."));
    }

    return paths;
  }

  /// <inheritdoc />
  public async Task ShowAboutAsync()
  {
    await _dialogService.ShowDialogAsync(
      nameof(AboutDialogView),
      new DialogParameters
      {
        { KnownDialogParameters.WindowName, nameof(AboutDialogWindow) },
        { KnownDialogParameters.ShowNonModal, false },
      });
  }

  /// <summary>Opens the native file manager and selects the file on Windows and macOS, or opens its containing folder on Linux.</summary>
  /// <param name="path">The fully qualified path of an existing local file.</param>
  /// <returns>A completed task after launching the file manager.</returns>
  public Task ShowInFileExplorerAsync(string path)
  {
    if (!Path.IsPathFullyQualified(path) || !File.Exists(path))
      throw new FileNotFoundException("The file is unavailable or no longer exists.", path);

    var start = new ProcessStartInfo { UseShellExecute = false };
    if (OperatingSystem.IsWindows())
    {
      start.FileName = "explorer.exe";
      start.Arguments = "/select,\"" + path + "\"";
    }
    else
    {
      start.FileName = OperatingSystem.IsMacOS() ? "open" : "xdg-open";
      if (OperatingSystem.IsMacOS())
        start.ArgumentList.Add("-R");

      start.ArgumentList.Add(OperatingSystem.IsMacOS() ? path : Path.GetDirectoryName(path)!);
    }

    using var process = Process.Start(start);
    return Task.CompletedTask;
  }

  /// <inheritdoc />
  public async Task ShowMessageAsync(string title, string message) =>
    await ShowDialogAsync(title, message, false);

  /// <inheritdoc />
  public async Task<NewFileResult?> ShowNewFileAsync(string? projectPath, string? solutionPath, string suggestedName)
  {
    var result = await _dialogService.ShowDialogAsync(nameof(NewFileDialogView), new DialogParameters
    {
      { KnownDialogParameters.WindowName, nameof(NewFileDialogWindow) },
      { KnownDialogParameters.ShowNonModal, false },
      { NewFileDialogViewModel.ProjectKey, projectPath ?? string.Empty },
      { NewFileDialogViewModel.SolutionKey, solutionPath ?? string.Empty },
      { FileNameKey, suggestedName },
    });

    return result.Result == ButtonResult.OK ? result.Parameters.GetValue<NewFileResult>(NewFileDialogViewModel.ResultKey) : null;
  }

  /// <inheritdoc />
  public async Task<string?> ShowNewProjectAsync()
  {
    var result = await _dialogService.ShowDialogAsync(nameof(NewProjectDialogView), new DialogParameters
    {
      { KnownDialogParameters.WindowName, nameof(NewProjectDialogWindow) },
      { KnownDialogParameters.ShowNonModal, false },
    });

    return result.Result == ButtonResult.OK ? result.Parameters.GetValue<string>(NewProjectDialogViewModel.SolutionPathKey) : null;
  }

  /// <inheritdoc />
  public Task ShowOptionsAsync() => ShowOptionsAsync(string.Empty);

  /// <inheritdoc />
  public async Task ShowOptionsAsync(string categoryKey) =>
    await _dialogService.ShowDialogAsync(nameof(OptionsDialogView), new DialogParameters
    {
      { KnownDialogParameters.WindowName, nameof(OptionsDialogWindow) },
      { KnownDialogParameters.ShowNonModal, false },
      { OptionsDialogViewModel.CategoryKeyParameter, categoryKey },
    });

  /// <summary>Builds native picker filters from registered file types and templates.</summary>
  /// <param name="includeProjects">Whether to include the workspace formats accepted by Open.</param>
  /// <returns>The ordered file type filters for the native picker.</returns>
  internal IReadOnlyList<FilePickerFileType> FileFilters(bool includeProjects)
  {
    var patterns = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
    var types = new List<FilePickerFileType>();
    if (includeProjects)
    {
      patterns.UnionWith(_addins.Workspaces.ManifestPatterns);
      foreach (var type in _addins.GetMimeTypes().Types)
      {
        patterns.UnionWith(type.Patterns);
        types.Add(new FilePickerFileType(type.Description) { Patterns = type.Patterns });
      }
    }

    foreach (var extension in _addins.Workspaces.Bindings.SourceExtensions)
      AddExtension(extension);

    foreach (var template in _addins.GetFileTemplates())
      AddExtension(template.Extension);

    // Templates and bindings can contribute the same extension.
    void AddExtension(string extension)
    {
      if (extension.Length > 0 && patterns.Add("*" + extension))
        types.Add(new FilePickerFileType(extension) { Patterns = ["*" + extension] });
    }

    if (includeProjects)
    {
      types.Insert(0, new FilePickerFileType("Supported files") { Patterns = [.. patterns] });
      types.Add(FilePickerFileTypes.All);
    }
    else
    {
      types.Insert(0, FilePickerFileTypes.All);
    }

    return types;
  }

  /// <summary>Displays a named pair of file actions using the existing Prism editor dialog.</summary>
  /// <param name="title">Dialog caption.</param>
  /// <param name="message">Explanation of the affected files.</param>
  /// <param name="accept">Affirmative action.</param>
  /// <param name="decline">Negative action.</param>
  private async Task<ButtonResult> AskFileActionAsync(string title, string message, string accept, string decline)
  {
    var result = await _dialogService.ShowDialogAsync(nameof(EditorDialogView), new DialogParameters
    {
      { TitleKey, title },
      { MessageKey, message },
      { AcceptKey, accept },
      { DeclineKey, decline },
      { KnownDialogParameters.WindowName, nameof(EditorDialogWindow) },
    });

    return result.Result;
  }

  /// <summary>Displays the destructive action and any unsaved changes warning.</summary>
  /// <param name="title">Dialog caption.</param>
  /// <param name="message">Description and location of the item.</param>
  /// <param name="hasUnsavedChanges">Whether to warn about unsaved edits.</param>
  /// <returns>True only when the user confirms deletion.</returns>
  private async Task<bool> ConfirmDeletionAsync(string title, string message, bool hasUnsavedChanges)
  {
    if (hasUnsavedChanges)
      message += "\nUnsaved changes in the editor will be discarded.";

    var result = await _dialogService.ShowDialogAsync(nameof(EditorDialogView), new DialogParameters
    {
      { TitleKey, title },
      { MessageKey, message },
      { ConfirmDeleteKey, true },
      { KnownDialogParameters.WindowName, nameof(EditorDialogWindow) },
    });

    return result.Result == ButtonResult.Yes;
  }

  /// <summary>Displays the shared rename prompt.</summary>
  /// <param name="title">Dialog caption.</param>
  /// <param name="message">Instructions specific to the rename target.</param>
  /// <param name="fileName">Initial editable name.</param>
  private async Task<string?> PromptRenameAsync(string title, string message, string fileName)
  {
    var result = await _dialogService.ShowDialogAsync(nameof(EditorDialogView), new DialogParameters
    {
      { TitleKey, title },
      { MessageKey, message },
      { RenameKey, true },
      { FileNameKey, fileName },
      { KnownDialogParameters.WindowName, nameof(EditorDialogWindow) },
      { KnownDialogParameters.ShowNonModal, false },
    });
    return result.Result == ButtonResult.OK ? result.Parameters.GetValue<string>(FileNameKey) : null;
  }

  /// <summary>Shows the editor dialog with the specified title, message, and save confirmation option.</summary>
  /// <param name="title">The text displayed as the dialog title.</param>
  /// <param name="message">The text displayed in the dialog content area.</param>
  /// <param name="confirmSave">A value indicating whether the dialog prompts to confirm saving.</param>
  /// <returns>A task that represents the asynchronous dialog operation and contains the dialog result.</returns>
  private Task<IDialogResult> ShowDialogAsync(string title, string message, bool confirmSave) =>
    _dialogService.ShowDialogAsync(nameof(EditorDialogView), new DialogParameters
    {
      { TitleKey, title },
      { MessageKey, message },
      { ConfirmSaveKey, confirmSave },
      { KnownDialogParameters.WindowName, nameof(EditorDialogWindow) },
    });
}
