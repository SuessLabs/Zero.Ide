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
using Zero.Ide.Models;
using Zero.Ide.ViewModels;
using Zero.Ide.Views;

namespace Zero.Ide.Services;

public class EditorDialogService : IEditorDialogService
{
  public const string ConfirmSaveKey = "confirmSave";
  public const string ConfirmUpdateKey = "confirmUpdate";

  /// <summary>The Prism parameter key carrying the initial filename and the confirmed replacement filename.</summary>
  public const string FileNameKey = "fileName";

  public const string MessageKey = "message";

  /// <summary>The Prism parameter key that enables the filename entry mode in the shared editor dialog.</summary>
  public const string RenameKey = "rename";

  public const string TitleKey = "title";

  private readonly IDialogService _dialogService;

  public EditorDialogService(IDialogService dialogService)
  {
    _dialogService = dialogService;
  }

  private static Window Owner =>
    (Application.Current?.ApplicationLifetime as IClassicDesktopStyleApplicationLifetime)?.MainWindow
    ?? throw new InvalidOperationException("The editor window is not available.");

  public async Task<string?> BrowseCompilerAsync()
  {
    var desktop = Application.Current?.ApplicationLifetime as IClassicDesktopStyleApplicationLifetime;
    Window? activeWindow = null;
    if (desktop is not null)
      foreach (var window in desktop.Windows)
        if (window.IsActive) activeWindow = window;

    var owner = activeWindow ?? Owner;

    var files = await owner.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
    {
      Title = "Select Zero compiler executable",
      AllowMultiple = false,
      FileTypeFilter = OperatingSystem.IsWindows()
        ? [new FilePickerFileType("Executables") { Patterns = ["*" + BuildConstants.WindowsExecutableExtension] }, FilePickerFileTypes.All]
        : [FilePickerFileTypes.All],
    });

    if (files.Count == 0)
      return null;

    return files[0].TryGetLocalPath()
      ?? throw new InvalidOperationException("Select a local compiler executable.");
  }

  public void CloseWindow() => Owner.Close();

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

  public async Task<IStorageFile?> GetLocalFileAsync(string path) =>
    await Owner.StorageProvider.TryGetFileFromPathAsync(path);

  public async Task<IStorageFile?> OpenFileAsync()
  {
    var files = await OpenFilesAsync();
    return files.Count > 0 ? files[0] : null;
  }

  public async Task<IReadOnlyList<IStorageFile>> OpenFilesAsync() =>
    await Owner.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
    {
      Title = "Open solution, project, or source file",
      AllowMultiple = true,
      FileTypeFilter = [new FilePickerFileType("Zero and NSIS files")
      {
        Patterns =
        [
          SourceFileExtensions.AssemblyPattern,
          SourceFileExtensions.SourcePattern,
          SourceFileExtensions.HeaderPattern,
          SourceFileExtensions.ZeroPattern,
          SourceFileExtensions.ProjectPattern,
          "*.nsisproj", "*.nsi", "*.nsh", "*.nsl",
        ],
      }, FilePickerFileTypes.All],
    });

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

  public async Task<IStorageFile?> OpenProjectOrSolutionAsync()
  {
    var files = await Owner.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
    {
      Title = "Open solution or project",
      FileTypeFilter = [new FilePickerFileType("Solutions and projects")
      {
        Patterns = [SourceFileExtensions.ZeroPattern, SourceFileExtensions.ProjectPattern, "*.nsisproj"],
      }],
    });

    return files.Count > 0 ? files[0] : null;
  }

  /// <summary>Prompts for a new filename using the shared Prism editor dialog.</summary>
  /// <param name="fileName">The filename to prepopulate, including its extension.</param>
  /// <returns>The entered filename on confirmation, or null when canceled.</returns>
  public async Task<string?> RenameFileAsync(string fileName)
  {
    var result = await _dialogService.ShowDialogAsync(nameof(EditorDialogView), new DialogParameters
    {
      { TitleKey, "Rename file" },
      { MessageKey, "Enter a new filename, including its extension:" },
      { RenameKey, true },
      { FileNameKey, fileName },
      { KnownDialogParameters.WindowName, nameof(EditorDialogWindow) },
      { KnownDialogParameters.ShowNonModal, false },
    });
    return result.Result == ButtonResult.OK ? result.Parameters.GetValue<string>(FileNameKey) : null;
  }

  public Task<IStorageFile?> SaveFileAsync(string suggestedName) =>
      Owner.StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
      {
        Title = "Save source file",
        SuggestedFileName = suggestedName == "Untitled" ? "Untitled" + SourceFileExtensions.Assembly : suggestedName,
        ShowOverwritePrompt = true,
        FileTypeChoices =
        [
          new FilePickerFileType("Zero assembly")
        {
          Patterns = [SourceFileExtensions.AssemblyPattern]
        },
        new FilePickerFileType("Zero source") { Patterns = [SourceFileExtensions.SourcePattern] },
        new FilePickerFileType("NSIS files") { Patterns = ["*.nsi", "*.nsh", "*.nsl"] },
        FilePickerFileTypes.All,
        ],
      });

  public Task<IStorageFile?> SaveNewProjectAsync() =>
    Owner.StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
    {
      Title = "New project",
      SuggestedFileName = "Project" + SourceFileExtensions.Project,
      DefaultExtension = SourceFileExtensions.Project.TrimStart('.'),
      ShowOverwritePrompt = false,
      FileTypeChoices =
      [
        new FilePickerFileType("Zero project") { Patterns = [SourceFileExtensions.ProjectPattern] },
        new FilePickerFileType("NSIS project") { Patterns = ["*.nsisproj"] },
      ],
    });

  /// <inheritdoc />
  public async Task<IStorageFile?> SaveSolutionFileAsync(string suggestedName, string directory)
  {
    var storage = Owner.StorageProvider;
    return await storage.SaveFilePickerAsync(new FilePickerSaveOptions
    {
      Title = "Save solution",
      SuggestedFileName = suggestedName,
      SuggestedStartLocation = await storage.TryGetFolderFromPathAsync(directory),
      DefaultExtension = SourceFileExtensions.Zero.TrimStart('.'),
      ShowOverwritePrompt = true,
      FileTypeChoices = [new FilePickerFileType("Zero solution") { Patterns = [SourceFileExtensions.ZeroPattern] }],
    });
  }

  public async Task ShowAboutAsync() =>
      await _dialogService.ShowDialogAsync(
        nameof(AboutDialogView),
        new DialogParameters
        {
          { KnownDialogParameters.WindowName, nameof(AboutDialogWindow) },
          { KnownDialogParameters.ShowNonModal, false },
        });

  /// <summary>Opens the native file manager and selects the file on Windows and macOS, or opens its containing folder on Linux.</summary>
  /// <param name="path">The fully qualified path of an existing local file.</param>
  /// <returns>A completed task after launching the file manager.</returns>
  public Task ShowInFileExplorerAsync(string path)
  {
    if (!Path.IsPathFullyQualified(path) || !File.Exists(path))
      throw new FileNotFoundException("The workspace file is unavailable.", path);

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

  public async Task ShowMessageAsync(string title, string message) =>
      await ShowDialogAsync(title, message, false);

  public Task ShowOptionsAsync() => ShowOptionsAsync(string.Empty);

  public async Task ShowOptionsAsync(string categoryKey) =>
    await _dialogService.ShowDialogAsync(nameof(OptionsDialogView), new DialogParameters
    {
      { KnownDialogParameters.WindowName, nameof(OptionsDialogWindow) },
      { KnownDialogParameters.ShowNonModal, false },
      { OptionsDialogViewModel.CategoryKeyParameter, categoryKey },
    });

  private Task<IDialogResult> ShowDialogAsync(string title, string message, bool confirmSave) =>
    _dialogService.ShowDialogAsync(nameof(EditorDialogView), new DialogParameters
    {
      { TitleKey, title },
      { MessageKey, message },
      { ConfirmSaveKey, confirmSave },
      { KnownDialogParameters.WindowName, nameof(EditorDialogWindow) },
    });
}
