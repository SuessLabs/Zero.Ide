// Copyright Xeno Innovations, Inc. 2026
// See the LICENSE file in the project root for more information.

using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using Avalonia.Platform.Storage;
using Zero.Ide.Docking;
using Zero.Ide.Events;
using Zero.Ide.Models;
using Zero.Ide.Services;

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

  /// <summary>Checks whether a local file belongs to a directory or one of its subdirectories.</summary>
  /// <param name="directory">The candidate parent directory.</param>
  /// <param name="path">The absolute path to the open file.</param>
  /// <returns>Whether the file falls inside the directory.</returns>
  private static bool IsWithinDirectory(string directory, string path)
  {
    var relative = Path.GetRelativePath(directory, path);
    return
      !Path.IsPathRooted(relative) &&
      relative != ".." &&
      !relative.StartsWith(".." + Path.DirectorySeparatorChar, StringComparison.Ordinal);
  }

  /// <summary>Opens a solution or project and makes its startup project available to the build commands.</summary>
  /// <param name="path">The local solution or project file to open.</param>
  /// <returns>A task that completes after Solution Explorer is updated.</returns>
  private async Task OpenManifestAsync(string path)
  {
    path = Path.GetFullPath(path);
    var workspace = await Task.Run(() => ProjectWorkspaceLoader.Load(path));
    SolutionExplorer.LoadManifest(path, workspace.Root);

    SetStartupProject(workspace.StartupProject, manifestOpen: true);
    DockFactory.ShowExplorer();

    _events?.Publish(new WorkspaceOpenedEvent(Path.GetDirectoryName(path)!));
    Status = $"Opened {Path.GetFileName(path)}";
  }

  /// <summary>Refreshes the F5 hints when the workspace or debugger changes the shortcut's action.</summary>
  private void RaiseStartGesturesChanged()
  {
    RaisePropertyChanged(nameof(ProjectRunGesture));
    RaisePropertyChanged(nameof(DebugContinueGesture));
    RaisePropertyChanged(nameof(DebugPlayLabel));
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

  /// <summary>Saves edited project sources and included files before compilation.</summary>
  /// <param name="project">The project whose source and include directories will be built.</param>
  /// <returns>A task whose result indicates whether compilation can proceed.</returns>
  private async Task<bool> SaveProjectSourcesAsync(ZeroProject project)
  {
    var projectDirectory = Path.GetDirectoryName(project.Path)!;
    foreach (var document in new List<EditorDocument>(Documents))
    {
      if (!document.Editor.IsModified || document.File?.TryGetLocalPath() is not { } path)
        continue;

      var inProject = SameSource(project.EntryPath, path) || IsWithinDirectory(projectDirectory, path);
      foreach (var include in project.Options.IncludeDirectories)
      {
        if (inProject)
          break;

        inProject = IsWithinDirectory(include, path);
      }

      if (inProject && !await SaveAsync(document, false))
        return false;
    }

    return true;
  }

  /// <summary>Updates the build target when a solution, project, or folder opens.</summary>
  /// <param name="project">The startup project, if the workspace has one.</param>
  /// <param name="manifestOpen">Whether the current workspace was opened from a manifest.</param>
  private void SetStartupProject(ZeroProject? project, bool manifestOpen)
  {
    _startupProject = project;
    _manifestOpen = manifestOpen;

    RaisePropertyChanged(nameof(HasBuildTarget));
    RaiseStartGesturesChanged();
  }
}
