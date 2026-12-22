// Copyright Xeno Innovations, Inc. 2026
// See the LICENSE file in the project root for more information.

using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using Avalonia.Platform.Storage;
using Prism.Commands;
using Zero.Ide.Docking;
using Zero.Ide.Events;
using Zero.Ide.Models;
using Zero.Ide.Services;

namespace Zero.Ide.ViewModels;

public partial class MainWindowViewModel
{
  private (string Path, DateTime LastWrite, string Text)? _intelliSenseEntry;

  /// <summary>Requests the window's add-in-backed Welcome Page after a workspace closes.</summary>
  internal event Action? WelcomePageRequested;

  /// <summary>Gets the command that closes the open folder and returns to Welcome.</summary>
  public DelegateCommand CmdCloseFolder { get; }

  /// <summary>Gets the command that closes a standalone project or solution root.</summary>
  public DelegateCommand CmdCloseSolution { get; }

  /// <summary>Opens the same project wizard from File and the Welcome Page.</summary>
  public DelegateCommand CmdNewProject { get; }

  /// <summary>Gets the command that creates a solution from the open folder.</summary>
  public DelegateCommand CmdSaveFolderAsSolution { get; }

  /// <summary>Gets the command that saves the selected solution or project.</summary>
  public DelegateCommand CmdSaveSelectedManifest { get; }

  /// <summary>Gets the command that saves the selected solution under a different path.</summary>
  public DelegateCommand CmdSaveSolutionAs { get; }

  internal DelegateCommand CmdOpenProject { get; }

  internal AsyncDelegateCommand<RecentWorkspace> CmdOpenRecentWorkspace { get; }

  internal RecentWorkspaceService RecentWorkspaces { get; }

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

  /// <summary>Matches declared files and include directories without expanding folders or reading manifests again.</summary>
  /// <param name="node">Project, solution, virtual folder or file in the loaded workspace.</param>
  /// <param name="path">Local file path of the editor tab.</param>
  /// <returns>Whether the file is part of the workspace.</returns>
  private static bool ContainsWorkspaceFile(WorkspaceNode node, string path)
  {
    if (node.CanExpand)
      return IsWithinDirectory(node.Path, path);

    if (!node.IsDirectory)
      return SameSource(node.Path, path);

    foreach (var child in node.Children)
      if (ContainsWorkspaceFile(child, path))
        return true;

    return false;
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

  /// <summary>Adds selected existing files to the currently selected project node in Solution Explorer.</summary>
  /// <remarks>
  ///   Returns without changes when no project node is selected, no files are chosen, or all selected
  ///   files are already included in the target project. Updates status text and displays newly added files when
  ///   additions occur.
  /// </remarks>
  /// <returns>A task that represents the asynchronous add operation.</returns>
  private async Task AddExistingFilesAsync()
  {
    if (SolutionExplorer.SelectedNode is not { IsProject: true } target)
      return;

    var paths = await _dialogs.SelectProjectFilesAsync(
      Path.GetDirectoryName(target.Path)!, Workspaces.ProjectFileExtensions(target.Path));
    if (paths.Count == 0)
      return;

    var added = await Task.Run(() => Workspaces.AddExistingFiles(target.Path, paths));
    ShowAddedFiles(target, added);
  }

  /// <summary>Closes workspace tabs and returns to Welcome only after all save decisions succeed.</summary>
  private async Task CloseWorkspaceAsync()
  {
    var root = SolutionExplorer.Roots[0];
    if (!await TryCloseWorkspaceAsync(root))
      return;

    WelcomePageRequested?.Invoke();
    Status = $"Closed {root.Name}";
  }

  /// <summary>Imports a drop into its owning project without changing the startup project or entry.</summary>
  /// <param name="project">Project whose manifest receives the new references.</param>
  /// <param name="target">Project root or physical directory under the pointer.</param>
  /// <param name="paths">Local files to copy into the destination.</param>
  private async Task DropProjectFilesAsync(WorkspaceNode project, WorkspaceNode target, IReadOnlyList<string> paths)
  {
    if (IsBusy || IsDebugging)
      return;

    IsBusy = true;
    try
    {
      var directory = target.IsProject ? Path.GetDirectoryName(project.Path)! : target.Path;
      var added = await Task.Run(() => Workspaces.AddExistingFiles(project.Path, paths, directory));
      ShowAddedFiles(project, added);

      if (!target.IsProject)
        await target.RefreshFolderAsync();

      SolutionExplorer.SelectedNode = target;
    }
    catch (Exception ex)
    {
      await _dialogs.ShowMessageAsync("Unable to add files", ex.Message);
    }
    finally
    {
      IsBusy = false;
    }
  }

  /// <summary>Opens a template draft or reflects a newly persisted file in the selected project and editor.</summary>
  private async Task NewFileAsync()
  {
    var target = SolutionExplorer.SelectedNode is { IsProject: true } node ? node : null;
    var result = await _dialogs.ShowNewFileAsync(target?.Path, SolutionExplorer.SolutionPath, $"Untitled{_untitledCount + 1}");
    if (result is null)
      return;

    _untitledCount++;
    if (result.Path is { } path)
    {
      if (target != null)
        ShowAddedFiles(target, [path]);

      var file = await _dialogs.GetLocalFileAsync(path)
        ?? throw new IOException($"Created '{path}' but could not open it.");

      await OpenDocumentAsync(file);
    }
    else
    {
      var editor = new EditorViewModel(_settings);
      editor.Load(string.Empty, result.Name);
      editor.Text = result.Content;
      AddDocument(new EditorDocument(editor));
    }

    Status = $"Created {result.Name}";
  }

  /// <summary>Opens the generated solution and sets its startup project as the build target.</summary>
  private async Task NewProjectAsync()
  {
    if (await _dialogs.ShowNewProjectAsync() is not { } path)
      return;

    if (await OpenManifestAsync(path))
      Status = $"Created {Path.GetFileName(path)}";
  }

  /// <summary>Opens a solution or project and makes its startup project available to the build commands.</summary>
  /// <param name="path">The local solution or project file to open.</param>
  /// <returns>True if the manifest opened, or false if the user canceled the switch.</returns>
  private async Task<bool> OpenManifestAsync(string path)
  {
    path = Path.GetFullPath(path);
    // Validate the destination before prompting. Refreshing the same manifest keeps its tabs.
    var workspace = await Task.Run(() => Workspaces.Load(path));

    if (WorkspaceToReplace(path) is { } current && !await TryCloseWorkspaceAsync(current))
      return false;

    ShowManifest(path, workspace);
    DockFactory.CloseWelcomePage();
    Status = $"Opened {Path.GetFileName(path)}";
    return true;
  }

  private async Task OpenProjectAsync()
  {
    var file = await _dialogs.OpenProjectOrSolutionAsync();
    if (file is null)
      return;

    var path = file.TryGetLocalPath();
    if (path is null || !Workspaces.IsManifest(path))
      throw new InvalidOperationException("Choose a local solution or a supported project.");

    await OpenManifestAsync(path);
  }

  private async Task OpenRecentWorkspaceAsync(RecentWorkspace? item)
  {
    if (item is null || IsBusy || IsDebugging)
      return;

    IsBusy = true;
    try
    {
      if (!(item.IsFolder ? Directory.Exists(item.Path) : File.Exists(item.Path)))
      {
        RecentWorkspaces.Remove(item);
        throw new FileNotFoundException($"The recent workspace is unavailable: {item.Path}");
      }

      if (item.IsFolder)
        await OpenWorkspaceFolderAsync(item.Path);
      else
        await OpenManifestAsync(item.Path);
    }
    catch (Exception ex)
    {
      await _dialogs.ShowMessageAsync("Unable to open recent workspace", ex.Message);
    }
    finally
    {
      IsBusy = false;
    }
  }

  /// <summary>Opens a folder after confirming changes in the current workspace.</summary>
  /// <param name="path">Folder selected by the picker or the recent workspace list.</param>
  private async Task OpenWorkspaceFolderAsync(string path)
  {
    path = Path.GetFullPath(path);
    if (!Directory.Exists(path))
      throw new DirectoryNotFoundException($"The workspace folder is unavailable: {path}");

    if (WorkspaceToReplace(path) is { } current)
    {
      if (!await TryCloseWorkspaceAsync(current))
        return;

      DockFactory.CloseWelcomePage();
    }

    SolutionExplorer.LoadFolder(path);
    SetStartupProject(null, manifestOpen: false);

    DockFactory.ShowExplorer();
    RecentWorkspaces.Record(path, isFolder: true);

    _events?.Publish(new WorkspaceOpenedEvent(path));
    Status = $"Opened {path}";
  }

  /// <summary>Gets a local solution path from the save picker.</summary>
  /// <param name="name">The proposed filename.</param>
  /// <param name="directory">The directory initially shown by the picker.</param>
  /// <returns>The selected local solution path, or null if canceled.</returns>
  private async Task<string?> PickSolutionPathAsync(string name, string directory)
  {
    var file = await _dialogs.SaveSolutionFileAsync(name, directory);
    if (file is null)
      return null;

    var path = file.TryGetLocalPath();
    if (path is null || !string.Equals(Path.GetExtension(path), ProjectWorkspaceLoader.SolutionExtension, StringComparison.OrdinalIgnoreCase))
      throw new InvalidOperationException($"Choose a local {ProjectWorkspaceLoader.SolutionExtension} solution file.");

    return Path.GetFullPath(path);
  }

  /// <summary>Refreshes the F5 hints when the workspace or debugger changes the shortcut's action.</summary>
  private void RaiseStartGesturesChanged()
  {
    RaisePropertyChanged(nameof(ProjectRunGesture));
    RaisePropertyChanged(nameof(DebugContinueGesture));
    RaisePropertyChanged(nameof(DebugPlayLabel));
  }

  private string? ReadIntelliSenseProjectEntry()
  {
    if (_startupProject?.EntryPath is not { } path)
      return null;

    var comparison = OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
    foreach (var document in Documents)
      if (string.Equals(document.File?.TryGetLocalPath(), path, comparison))
        return document.Editor.Text;

    try
    {
      var lastWrite = File.GetLastWriteTimeUtc(path);
      if (_intelliSenseEntry is { } cached && cached.LastWrite == lastWrite && cached.Path.Equals(path, comparison))
        return cached.Text;

      var text = File.ReadAllText(path);
      _intelliSenseEntry = (path, lastWrite, text);
      return text;
    }
    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
    {
      return null;
    }
  }

  /// <summary>Unlinks the selection, optionally deleting it and closing its editor after confirmation.</summary>
  private async Task RemoveFromProjectAsync(bool deleteFromDisk)
  {
    if (SolutionExplorer.SelectedNode is not { ProjectOwner: { } owner, IsProjectEntry: false } file)
      return;

    var path = file.Path;
    var open = new List<EditorDocument>();
    if (deleteFromDisk)
    {
      foreach (var document in Documents)
        if (document.File?.TryGetLocalPath() is { } local && SameSource(local, path))
          open.Add(document);

      if (!await _dialogs.ConfirmDeleteAsync(path, owner.Name, open.Exists(document => document.Editor.IsModified)))
        return;
    }

    var project = await Task.Run(() => Workspaces.RemoveProjectFile(owner.Path, path, deleteFromDisk));
    owner.Children.Remove(file);
    SolutionExplorer.SelectedNode = owner;

    if (owner.IsStartupProject)
      SetStartupProject(project, manifestOpen: true);

    foreach (var document in open)
      RemoveDocument(document);

    Status = deleteFromDisk ? $"Deleted {path}" : $"Removed {file.Name} from {owner.Name}";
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

  /// <summary>Prompts for a destination and saves the open folder as a solution.</summary>
  /// <returns>A task that completes when the solution opens or the picker is canceled.</returns>
  private async Task SaveFolderAsSolutionAsync()
  {
    var folder = SolutionExplorer.WorkspacePath!;
    var name = Path.GetFileName(Path.TrimEndingDirectorySeparator(folder));
    var destination = await PickSolutionPathAsync((name.Length == 0 ? "Solution" : name) + ProjectWorkspaceLoader.SolutionExtension, folder);
    if (destination is null)
      return;

    var workspace = await Task.Run(() => Workspaces.SaveFolderAsSolution(folder, destination));
    ShowManifest(destination, workspace);
    DockFactory.CloseWelcomePage();
    Status = $"Saved {Path.GetFileName(destination)}";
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
      foreach (var file in project.Files)
        inProject |= SameSource(file, path);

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

  /// <summary>Saves the selected manifest and any edited sources for a selected project.</summary>
  /// <returns>A task that completes after saving the selected item.</returns>
  private async Task SaveSelectedManifestAsync()
  {
    var node = SolutionExplorer.SelectedNode!;
    if (node.IsSolution)
    {
      var workspace = await Task.Run(() => Workspaces.SaveSolution(node.Path, node.Path));
      ShowManifest(node.Path, workspace);
    }
    else
    {
      var project = await Task.Run(() => Workspaces.SaveProject(node.Path));
      if (!await SaveProjectSourcesAsync(project))
        return;

      if (_startupProject is { } startup && SameSource(startup.Path, project.Path))
        SetStartupProject(project, manifestOpen: true);
    }

    Status = $"Saved {node.Name}";
  }

  /// <summary>Saves the current solution to a chosen path and opens the saved copy.</summary>
  /// <returns>A task that completes when the new solution opens or the picker is canceled.</returns>
  private async Task SaveSolutionAsAsync()
  {
    var path = SolutionExplorer.SolutionPath!;
    var destination = await PickSolutionPathAsync(Path.GetFileName(path), Path.GetDirectoryName(path)!);
    if (destination is null)
      return;

    var workspace = await Task.Run(() => Workspaces.SaveSolution(path, destination));
    ShowManifest(destination, workspace);
    Status = $"Saved {Path.GetFileName(destination)}";
  }

  /// <summary>Updates the build target when a solution, project, or folder opens.</summary>
  /// <param name="project">The startup project, if the workspace has one.</param>
  /// <param name="manifestOpen">Whether the current workspace was opened from a manifest.</param>
  private void SetStartupProject(ZeroProject? project, bool manifestOpen)
  {
    _startupProject = project;
    _manifestOpen = manifestOpen;
    _intelliSenseEntry = null;

    RaisePropertyChanged(nameof(HasBuildTarget));
    RaiseStartGesturesChanged();
  }

  /// <summary>Changes the selected script without switching the solution's startup project.</summary>
  private async Task SetWorkspaceStartupFileAsync(WorkspaceNode node)
  {
    if (IsBusy || IsDebugging || node.ProjectOwner is not { } owner || !node.CanBeStartupFile)
      return;

    IsBusy = true;
    try
    {
      var project = await Task.Run(() => Workspaces.SaveStartupFile(owner.Path, node.Path));
      foreach (var child in owner.Children)
        child.IsProjectEntry = ReferenceEquals(child, node);

      if (owner.IsStartupProject)
        SetStartupProject(project, manifestOpen: true);

      Status = $"Startup file set to {node.Name}";
    }
    catch (Exception ex)
    {
      await _dialogs.ShowMessageAsync("Unable to set startup file", ex.Message);
    }
    finally
    {
      IsBusy = false;
    }
  }

  /// <summary>Persists a project context-menu selection and updates the F5 target.</summary>
  /// <param name="node">The project node selected in Solution Explorer.</param>
  /// <returns>A task that completes after the startup selection is saved or a failure is reported.</returns>
  private async Task SetWorkspaceStartupProjectAsync(WorkspaceNode node)
  {
    if (IsBusy || IsDebugging || SolutionExplorer.SolutionPath is not { } solutionPath)
      return;

    IsBusy = true;
    try
    {
      var project = await Task.Run(() => Workspaces.SaveStartupProject(solutionPath, node.Path));
      SolutionExplorer.MarkStartupProject(node);
      SetStartupProject(project, manifestOpen: true);
      Status = $"Startup project set to {node.Name}";
    }
    catch (Exception ex)
    {
      await _dialogs.ShowMessageAsync("Unable to set startup project", ex.Message);
    }
    finally
    {
      IsBusy = false;
    }
  }

  /// <summary> Adds file nodes for the specified paths to the target workspace node, expands the node, and updates the startup project file list when applicable.</summary>
  /// <remarks>
  ///   If the target is the startup project and startup project data is available, the startup project
  ///   is updated with the added paths and reopened with the manifest.
  /// </remarks>
  /// <param name="target">The workspace node that receives the new file child nodes.</param>
  /// <param name="paths">The file paths to add as child nodes.</param>
  private void ShowAddedFiles(WorkspaceNode target, IReadOnlyList<string> paths)
  {
    if (paths.Count == 0)
    {
      Status = $"Selected files already belong to {target.Name}";
      return;
    }

    foreach (var path in paths)
      target.Children.Add(Workspaces.ProjectFileNode(target, path));

    target.IsExpanded = true;
    if (target.IsStartupProject && _startupProject is { } startup)
      SetStartupProject(startup with { Files = [.. startup.Files, .. paths] }, manifestOpen: true);

    Status = paths.Count == 1 ? $"Added {Path.GetFileName(paths[0])} to {target.Name}" : $"Added {paths.Count} files to {target.Name}";
  }

  /// <summary>Shows a loaded or saved workspace and activates its startup target.</summary>
  /// <param name="path">The manifest path.</param>
  /// <param name="workspace">The resolved workspace model.</param>
  private void ShowManifest(string path, ProjectWorkspace workspace)
  {
    SolutionExplorer.LoadManifest(path, workspace.Root);

    SetStartupProject(workspace.StartupProject, manifestOpen: true);
    DockFactory.ShowExplorer();
    RecentWorkspaces.Record(path, isFolder: false);

    _events?.Publish(new WorkspaceOpenedEvent(Path.GetDirectoryName(path)!));
  }

  /// <summary>Closes the loaded workspace and its tabs without changing the destination page.</summary>
  /// <param name="root">The open folder, project or solution root, independent of the selected tree item.</param>
  /// <returns>False if a save prompt or file picker was canceled.</returns>
  private async Task<bool> TryCloseWorkspaceAsync(WorkspaceNode root)
  {
    var documents = new List<EditorDocument>();

    foreach (var document in Documents)
      if (document.File?.TryGetLocalPath() is { } path && ContainsWorkspaceFile(root, path))
        documents.Add(document);

    if (!await ConfirmAndCloseDocumentsAsync(documents))
      return false;

    SolutionExplorer.ClearWorkspace();
    SetStartupProject(null, manifestOpen: false);

    _events?.Publish(new WorkspaceClosedEvent());

    return true;
  }

  /// <summary>Returns the outgoing workspace root, skipping initial opens and refreshes of the same path.</summary>
  /// <param name="destination">Validated folder or manifest path to open.</param>
  private WorkspaceNode? WorkspaceToReplace(string destination)
  {
    if (SolutionExplorer.Roots is not [var root])
      return null;

    return SameSource(Path.TrimEndingDirectorySeparator(root.Path), Path.TrimEndingDirectorySeparator(destination))
      ? null
      : root;
  }
}
