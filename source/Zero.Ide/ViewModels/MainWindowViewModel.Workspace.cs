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
using Zero.Ide.Extensibility.Build;
using Zero.Ide.Models;
using Zero.Ide.Services.Workspace;
using Zero.Ide.Templates;
using Zero.Ide.ViewModels.Editor;
using static Zero.Ide.Services.Workspace.ProjectWorkspaceLoader;

namespace Zero.Ide.ViewModels;

/// <summary>Opens, switches and closes workspaces, manages Solution Explorer file operations and selects startup projects and files.</summary>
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

  /// <summary>Gets the command that opens a project or solution.</summary>
  internal DelegateCommand CmdOpenProject { get; }

  /// <summary>Gets the command that reopens a recent workspace.</summary>
  internal AsyncDelegateCommand<RecentWorkspace> CmdOpenRecentWorkspace { get; }

  /// <summary>Gets the workspaces available from the recent items menu.</summary>
  internal RecentWorkspaceService RecentWorkspaces { get; }

  /// <summary>Renames a workspace file and retargets its open document while preserving unsaved edits and undo history.</summary>
  /// <param name="node">The real workspace file selected for renaming.</param>
  /// <param name="requestedName">The filename entered inline, or null to prompt with the modal rename dialog.</param>
  /// <returns>A task that completes after renaming, cancellation, or reporting a failure.</returns>
  public async Task RenameWorkspaceFileAsync(WorkspaceNode node, string? requestedName = null)
  {
    if (node.IsDirectory)
    {
      if (requestedName != null && requestedName != node.Name && SolutionExplorer.CanEditFolder(node))
        await ExecuteCommandAsync(() => ChangeFolderAsync(node, requestedName));

      return;
    }

    if (IsBusy || IsDebugging || node.IsPlaceholder)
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
      await RelocateFileAsync(node, newPath);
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

  /// <summary>Protects manifests in nested projects without scanning physical directories.</summary>
  /// <param name="node">Solution, group or project in the current workspace.</param>
  /// <param name="directory">Directory about to change.</param>
  /// <returns>True if the subtree contains a manifest in the specified directory.</returns>
  private static bool ContainsManifest(WorkspaceNode node, string directory)
  {
    if ((node.IsProject || node.IsSolution) && IsWithinDirectory(directory, node.Path))
      return true;

    foreach (var child in node.Children)
      if (child.IsDirectory && !child.CanExpand && ContainsManifest(child, directory))
        return true;

    return false;
  }

  /// <summary>Matches declared files and include directories without expanding folders or reading manifests again.</summary>
  /// <param name="node">Project, solution, virtual folder or file in the loaded workspace.</param>
  /// <param name="path">Local file path of the editor tab.</param>
  /// <returns>Whether the file is part of the workspace.</returns>
  private static bool ContainsWorkspaceFile(WorkspaceNode node, string path)
  {
    if (node.CanExpand)
      return IsWithinDirectory(node.Path, path) &&
             node.ProjectRoot?.Items?.Excludes(path) != true;

    if (!node.IsDirectory)
      return SameSource(node.Path, path);

    foreach (var child in node.Children)
      if (ContainsWorkspaceFile(child, path))
        return true;

    return false;
  }

  /// <summary>Rejects links along either side of a physical folder move.</summary>
  /// <param name="directory">Source folder or destination parent.</param>
  /// <param name="root">Workspace boundary.</param>
  private static void EnsureUnlinked(string directory, string root)
  {
    for (var current = new DirectoryInfo(directory); current != null && !SameSource(current.FullName, root); current = current.Parent)
      if ((current.Attributes & FileAttributes.ReparsePoint) != 0)
        throw new IOException("Cannot change a linked folder.");
  }

  /// <summary>Locates a displayed file without expanding unloaded directories.</summary>
  /// <param name="parent">Directory or project to search.</param>
  /// <param name="file">File row to locate.</param>
  /// <returns>The containing node, or null if the file was not found.</returns>
  private static WorkspaceNode? FindParent(WorkspaceNode parent, WorkspaceNode file)
  {
    foreach (var child in parent.Children)
    {
      if (child == file)
        return parent;

      if (child.CanExpand && FindParent(child, file) is { } match)
        return match;
    }

    return null;
  }

  /// <summary>Moves a directory without overwriting a destination, including case-only Windows renames.</summary>
  /// <param name="source">Current directory.</param>
  /// <param name="destination">New sibling directory.</param>
  private static void MoveDirectory(string source, string destination)
  {
    if (!SameSource(source, destination))
    {
      Directory.Move(source, destination);
      return;
    }

    var temporary = Path.Combine(Path.GetDirectoryName(source)!, Path.GetRandomFileName());
    Directory.Move(source, temporary);
    try
    {
      Directory.Move(temporary, destination);
    }
    catch
    {
      Directory.Move(temporary, source);
      throw;
    }
  }

  /// <summary>Updates loaded rows and lazy file lookups while preserving expansion and startup flags.</summary>
  /// <param name="root">Owning project or loose workspace root.</param>
  /// <param name="oldPath">Original directory.</param>
  /// <param name="destination">Renamed directory, or null to remove its subtree.</param>
  /// <param name="moving">Dragged row to retain when the path also appears under an include directory.</param>
  private static void UpdateFolderTree(WorkspaceNode root, string oldPath, string? destination, WorkspaceNode? moving)
  {
    var affected = new HashSet<WorkspaceNode>();
    Visit(root);
    if (root.ProjectFiles is { } files)
    {
      foreach (var file in files.Values)
        if (IsWithinDirectory(oldPath, file.Path))
          affected.Add(file);

      foreach (var node in affected)
        if (node.ProjectOwner == root)
          files.Remove(node.Path);
    }

    if (destination == null)
      return;

    foreach (var node in affected)
    {
      node.UpdateFilePath(Path.GetFullPath(Path.GetRelativePath(oldPath, node.Path), destination));
      if (node.ProjectOwner == root)
        root.ProjectFiles![node.Path] = node;
    }

    void Visit(WorkspaceNode parent)
    {
      for (var index = parent.Children.Count - 1; index >= 0; index--)
      {
        var child = parent.Children[index];
        if (child.IsPlaceholder)
          continue;

        if (IsWithinDirectory(oldPath, child.Path))
        {
          if (destination == null || (moving != null && child != moving && SameSource(child.Path, oldPath)))
          {
            parent.Children.RemoveAt(index);
            continue;
          }

          affected.Add(child);
        }

        if (child.CanExpand)
          Visit(child);
      }
    }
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

    // Files created outside the IDE may already belong to the project but have no row yet.
    var visible = new HashSet<string>(added, ProjectWorkspaceLoader.PathComparer);
    foreach (var path in paths)
      if (!target.ProjectFiles!.ContainsKey(path) && target.Items!.Includes(path))
        visible.Add(path);

    ShowAddedFiles(target, [.. visible]);
  }

  /// <summary>Moves, renames or stages deletion of a directory before committing its project and editor changes.</summary>
  /// <param name="folder">Live physical folder in Solution Explorer.</param>
  /// <param name="name">Confirmed inline name, or null to request permanent deletion.</param>
  /// <param name="target">Destination parent for a drag, or null for a rename or deletion.</param>
  /// <returns>A task that completes when the folder change finishes.</returns>
  private async Task ChangeFolderAsync(WorkspaceNode folder, string? name, WorkspaceNode? target = null)
  {
    if (!SolutionExplorer.CanEditFolder(folder))
      return;

    var owner = SolutionExplorer.FindProject(folder);
    var root = owner ?? SolutionExplorer.Roots[0];
    var oldPath = folder.Path;

    if (SolutionExplorer.SolutionPath is not null && ContainsManifest(SolutionExplorer.Roots[0], oldPath))
      throw new InvalidOperationException("The folder contains an open solution or project.");

    var parent = Path.GetDirectoryName(oldPath)!;
    var destination = name is null ? null :
      Path.Combine(target?.DirectoryPath ?? parent, TemplatePath.Validate(name, singleName: true));

    WorkspaceNode? previousParent = null;
    if (target != null)
    {
      previousParent = FindParent(root, folder) ?? throw new IOException("The folder is no longer in the project tree.");
      EnsureUnlinked(target.DirectoryPath, root.DirectoryPath);

      if (Path.Exists(destination))
        throw new IOException($"'{name}' already exists in the destination folder.");

      // Finish any pending scan before moving, so it cannot replace the reparented row.
      await target.LoadChildrenAsync();
      if (SolutionExplorer.FindProject(target) != owner)
        return;

      if (target.ErrorMessage.Length != 0)
        throw new IOException(target.ErrorMessage);
    }

    var open = new List<EditorDocument>();
    foreach (var document in Documents)
    {
      if (document.File?.TryGetLocalPath() is not { } path)
        continue;

      if (IsWithinDirectory(oldPath, path))
        open.Add(document);
      else if (destination != null && IsWithinDirectory(destination, path))
        throw new IOException("A file in the destination folder is already open.");
    }

    if (name is null)
    {
      if (owner?.ProjectFiles is { } files)
        foreach (var file in files.Values)
          if (file.IsProjectEntry && IsWithinDirectory(oldPath, file.Path))
            throw new InvalidOperationException("The folder contains the required startup file.");

      if (!await _dialogs.ConfirmDeleteFolderAsync(oldPath, open.Exists(d => d.Editor.IsModified)))
        return;
    }

    if (!SolutionExplorer.CanEditFolder(folder))
      return;

    EnsureUnlinked(oldPath, root.DirectoryPath);

    var movedPath = destination ?? Path.Combine(parent, $".zero-delete-{Guid.NewGuid():N}");
    var replacements = new List<(EditorDocument Document, IStorageFile File)>();
    ZeroProject? updated = null;
    MoveDirectory(oldPath, movedPath);

    try
    {
      if (destination != null)
        foreach (var document in open)
        {
          var path = Path.GetFullPath(Path.GetRelativePath(oldPath, document.File!.TryGetLocalPath()!), destination);
          var storage = await _dialogs.GetLocalFileAsync(path) ?? throw new IOException($"Cannot reopen '{path}'.");
          replacements.Add((document, storage));
        }

      if (owner != null)
        updated = Workspaces.UpdateFolderReferences(owner.Path, oldPath, destination);
    }
    catch
    {
      MoveDirectory(movedPath, oldPath);
      throw;
    }

    foreach (var (document, file) in replacements)
      document.File = file;

    UpdateFolderTree(root, oldPath, destination, target == null ? null : folder);
    if (owner != null && updated != null)
      owner.Items = updated.Items;

    if (owner?.IsStartupProject == true)
      SetStartupProject(updated, manifestOpen: true);

    if (name is null)
    {
      SolutionExplorer.SelectedNode = root;
      foreach (var document in open)
        RemoveDocument(document);

      try
      {
        await Task.Run(() => Directory.Delete(movedPath, recursive: true));
      }
      catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
      {
        throw new IOException($"The folder was removed from the workspace. Remaining files are in '{movedPath}'. {ex.Message}", ex);
      }
    }

    if (target != null && previousParent != null)
    {
      previousParent.Children.Remove(folder);
      target.Children.Add(folder);
      target.IsExpanded = true;
      SolutionExplorer.SelectedNode = folder;
      Status = $"Moved {folder.Name} to {target.Name}";
    }
    else
    {
      Status = name == null ? $"Deleted {oldPath}" : $"Renamed to {name}";
    }
  }

  /// <summary>Closes workspace tabs and returns to Welcome only after all save decisions succeed.</summary>
  /// <returns>A task that completes when the workspace close request finishes.</returns>
  private async Task CloseWorkspaceAsync()
  {
    var root = SolutionExplorer.Roots[0];
    if (!await TryCloseWorkspaceAsync(root))
      return;

    DockFactory.HideSolutionExplorer();
    WelcomePageRequested?.Invoke();
    Status = $"Closed {root.Name}";
  }

  /// <summary>Creates a named directory under the selected project or physical folder.</summary>
  /// <param name="target">The parent of the temporary tree row.</param>
  /// <param name="name">Directory name confirmed inline.</param>
  /// <returns>A task that completes when the folder creation request finishes.</returns>
  private async Task CreateFolderAsync(WorkspaceNode target, string name)
  {
    var owner = SolutionExplorer.FindProject(target);
    if (owner is null && !SolutionExplorer.IsFolderOpen)
      return;

    var path = Workspaces.CreateFolder(owner?.Path, target.DirectoryPath, name);
    if (target.IsProject)
      ProjectWorkspaceLoader.AddFolderNode(target, path);
    else
      await target.RefreshFolderAsync();

    target.IsExpanded = true;
    foreach (var child in target.Children)
      if (SameSource(child.Path, path))
        SolutionExplorer.SelectedNode = child;

    Status = $"Created {name}";
  }

  /// <summary>Imports a drop into its owning project without changing the startup project or entry.</summary>
  /// <param name="project">Project whose manifest receives the new references.</param>
  /// <param name="target">Project root or physical directory under the pointer.</param>
  /// <param name="paths">Local files to copy into the destination.</param>
  /// <returns>A task that completes when the dropped files have been processed.</returns>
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

  /// <summary>Moves the dragged item into the hovered row and reveals its new location.</summary>
  /// <param name="item">Live project file or folder row.</param>
  /// <param name="target">Destination folder or project root.</param>
  /// <returns>A task that completes when the move request finishes.</returns>
  private Task MoveProjectItemAsync(WorkspaceNode item, WorkspaceNode target) => ExecuteCommandAsync(async () =>
  {
    if (item.IsDirectory)
    {
      await ChangeFolderAsync(item, item.Name, target);
      return;
    }

    var file = item;
    var owner = file.ProjectOwner!;
    var parent = FindParent(owner, file) ?? throw new IOException("The source is no longer in the project tree.");
    await RelocateFileAsync(file, Path.Combine(target.DirectoryPath, file.Name));
    parent.Children.Remove(file);

    if (target.IsProject)
      target.Children.Add(file);
    else
      await target.RefreshFolderAsync();

    target.IsExpanded = true;
    SolutionExplorer.SelectedNode = file;
    Status = $"Moved {file.Name} to {target.Name}";
  });

  /// <summary>Opens a template draft or reflects a newly persisted file in the selected project and editor.</summary>
  /// <returns>A task that completes when the new file dialog has been handled.</returns>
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
  /// <returns>A task that completes when the new project wizard has been handled.</returns>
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
    var reopening = SolutionExplorer.Roots.Count == 0 || WorkspaceToReplace(path) != null;

    if (WorkspaceToReplace(path) is { } current && !await TryCloseWorkspaceAsync(current))
      return false;

    ShowManifest(path, workspace);
    DockFactory.CloseWelcomePage();
    Status = $"Opened {Path.GetFileName(path)}";
    if (reopening)
      await RestoreWorkspaceAsync(workspace.Root);
    return true;
  }

  /// <summary>Prompts for a project or solution to open.</summary>
  /// <returns>A task that completes when the workspace selection is handled.</returns>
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

  /// <summary>Loads a workspace selected from the recent items list.</summary>
  /// <param name="item">The recent workspace entry to reopen.</param>
  /// <returns>A task that completes when the recent workspace request finishes.</returns>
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
  /// <returns>A task that completes when the workspace folder request finishes.</returns>
  private async Task OpenWorkspaceFolderAsync(string path)
  {
    path = Path.GetFullPath(path);
    if (!Directory.Exists(path))
      throw new DirectoryNotFoundException($"The workspace folder is unavailable: {path}");

    var reopening = SolutionExplorer.Roots.Count == 0 || WorkspaceToReplace(path) != null;
    if (WorkspaceToReplace(path) is { } current)
    {
      if (!await TryCloseWorkspaceAsync(current))
        return;

      DockFactory.CloseWelcomePage();
    }

    SolutionExplorer.LoadFolder(path);
    SetStartupProject(null, manifestOpen: false);

    DockFactory.ShowSolutionExplorer(activate: false);
    RecentWorkspaces.Record(path, isFolder: true);

    _events?.Publish(new WorkspaceOpenedEvent(path));
    Status = $"Opened {path}";
    if (reopening)
      await RestoreWorkspaceAsync(SolutionExplorer.Roots[0]);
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

  /// <summary>Reads the startup source for project-aware completion.</summary>
  /// <returns>The entry source text, or null if unavailable.</returns>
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

  /// <summary>Moves a source and retargets its manifest and open editor, rolling back on failure.</summary>
  /// <param name="node">File being renamed or moved.</param>
  /// <param name="newPath">Absolute destination that must not already exist.</param>
  /// <returns>A task that completes when the file relocation finishes.</returns>
  private async Task RelocateFileAsync(WorkspaceNode node, string newPath)
  {
    var oldPath = node.Path;
    EditorDocument? open = null;
    foreach (var document in Documents)
    {
      if (document.File?.TryGetLocalPath() is not { } path)
        continue;

      if (SameSource(path, oldPath))
        open = document;
      else if (SameSource(path, newPath))
        throw new InvalidOperationException("The destination filename is already open in the editor.");
    }

    File.Move(oldPath, newPath);
    IStorageFile? storage = null;
    ZeroProject? updated = null;

    try
    {
      if (open is not null)
        storage = await _dialogs.GetLocalFileAsync(newPath) ?? throw new IOException("Cannot open the moved file.");

      if (node.ProjectOwner is { } project)
        updated = Workspaces.RetargetFile(project.Path, oldPath, newPath);
    }
    catch
    {
      File.Move(newPath, oldPath);
      throw;
    }

    if (open is not null)
    {
      open.File = storage;
      open.Editor.Rename(Path.GetFileName(newPath));
    }

    node.UpdateFilePath(newPath);
    if (node.ProjectOwner is { } owner)
    {
      owner.ProjectFiles!.Remove(oldPath);
      owner.ProjectFiles[newPath] = node;

      if (owner.IsStartupProject)
        SetStartupProject(updated, manifestOpen: true);
    }
  }

  /// <summary>Unlinks the selection, optionally deleting it and closing its editor after confirmation.</summary>
  /// <param name="deleteFromDisk">Whether to delete the underlying file as well as its project entry.</param>
  /// <returns>A task that completes when the removal request finishes.</returns>
  private async Task RemoveFromProjectAsync(bool deleteFromDisk)
  {
    if (SolutionExplorer.SelectedNode is { IsDirectory: true } folder)
    {
      if (deleteFromDisk)
      {
        await ChangeFolderAsync(folder, null);
      }
      else if (SolutionExplorer.CanRemoveItem && folder.ProjectRoot is { } root)
      {
        var updated = Workspaces.ExcludeFolder(root.Path, folder.Path);
        root.Items = updated.Items;

        UpdateFolderTree(root, folder.Path, null, null);
        SolutionExplorer.SelectedNode = root;

        if (root.IsStartupProject)
          SetStartupProject(updated, manifestOpen: true);
        Status = $"Excluded {folder.Name} from {root.Name}";
      }

      return;
    }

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

    owner.Items = project.Items;
    owner.ProjectFiles!.Remove(path);
    FindParent(owner, file)?.Children.Remove(file);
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
    foreach (var document in new List<EditorDocument>(Documents))
    {
      if (!document.Editor.IsModified || document.File?.TryGetLocalPath() is not { } path)
        continue;

      var inProject = SameSource(project.EntryPath, path) || project.Items.Includes(path) || project.DeclaredFiles.Contains(path);
      if (!inProject && project.Items.Excludes(path))
        continue;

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
      if (!await SavePendingProjectAsync(node.Path))
        return;

      // Rewriting a saved XML tab would invalidate its on-disk hash.
      var project = FindSourceDocument(node.Path) is null
        ? await Task.Run(() => Workspaces.SaveProject(node.Path))
        : Workspaces.ReadProject(node.Path);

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
    BuildConfigurations = project is null ? BuildConstants.Configurations : new List<string>(project.Configurations.Keys);
    if (!(project?.Configurations.ContainsKey(BuildConfiguration) ?? BuildConstants.IsSupportedConfiguration(BuildConfiguration)))
      BuildConfiguration = BuildConstants.DebugConfiguration;

    RaisePropertyChanged(nameof(BuildConfigurations));
    RaisePropertyChanged(nameof(BuildConfiguration));
    foreach (var document in Documents)
      document.Editor.ProjectFormatting = SolutionExplorer.FormattingFor(document.File?.TryGetLocalPath());

    _manifestOpen = manifestOpen;
    _intelliSenseEntry = null;
    _symbols = new();

    RaisePropertyChanged(nameof(HasBuildTarget));
    RaiseStartGesturesChanged();
  }

  /// <summary>Changes the selected script without switching the solution's startup project.</summary>
  /// <param name="node">The selected startup file.</param>
  /// <returns>A task that completes when the startup file request finishes.</returns>
  private async Task SetWorkspaceStartupFileAsync(WorkspaceNode node)
  {
    if (IsBusy || IsDebugging || node.ProjectOwner is not { } owner || !node.CanBeStartupFile)
      return;

    IsBusy = true;
    try
    {
      var project = await Task.Run(() => Workspaces.SaveStartupFile(owner.Path, node.Path));

      foreach (var child in owner.ProjectFiles!.Values)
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

    var project = Workspaces.ReadProject(target.Path);
    target.Items = project.Items;

    foreach (var path in paths)
      Workspaces.AddFileNode(target, path);

    target.IsExpanded = true;
    if (target.IsStartupProject)
      SetStartupProject(project, manifestOpen: true);

    Status = paths.Count == 1 ? $"Added {Path.GetFileName(paths[0])} to {target.Name}" : $"Added {paths.Count} files to {target.Name}";
  }

  /// <summary>Shows a loaded or saved workspace and activates its startup target.</summary>
  /// <param name="path">The manifest path.</param>
  /// <param name="workspace">The resolved workspace model.</param>
  private void ShowManifest(string path, ProjectWorkspace workspace)
  {
    SolutionExplorer.LoadManifest(path, workspace.Root);

    SetStartupProject(workspace.StartupProject, manifestOpen: true);
    DockFactory.ShowSolutionExplorer();
    RecentWorkspaces.Record(path, isFolder: false);

    _events?.Publish(new WorkspaceOpenedEvent(Path.GetDirectoryName(path)!));
  }

  /// <summary>Closes the loaded workspace and its tabs without changing the destination page.</summary>
  /// <param name="root">The open folder, project or solution root, independent of the selected tree item.</param>
  /// <returns>False if a save prompt or file picker was canceled.</returns>
  private async Task<bool> TryCloseWorkspaceAsync(WorkspaceNode root)
  {
    var documents = new List<EditorDocument>();

    // Collect any open documents that belong to the workspace being closed.
    foreach (var document in Documents)
      if (document.File?.TryGetLocalPath() is { } path && ContainsWorkspaceFile(root, path))
        documents.Add(document);

    var session = CaptureWorkspace();
    // Prompt for unsaved changes and close the documents if confirmed.
    if (!await ConfirmAndCloseDocumentsAsync(documents, _properties.ToArray()))
      return false;

    await SaveCheckpointAsync(session, CaptureRecovery());

    // Clear the workspace state
    _diagnosticsId = Guid.Empty;
    Search.Stop();
    FindResults.Show([], "No search yet.", false);
    _back.Clear();
    _forward.Clear();
    UpdateHistoryCommands();
    SetDiagnostics([]);
    BuildOutput = string.Empty;
    SolutionExplorer.ClearWorkspace();
    SetStartupProject(null, manifestOpen: false);

    // Raise the workspace closed event after the workspace state has been cleared.
    _events?.Publish(new WorkspaceClosedEvent());

    return true;
  }

  /// <summary>Returns the outgoing workspace root, skipping initial opens and refreshes of the same path.</summary>
  /// <param name="destination">Validated folder or manifest path to open.</param>
  /// <returns>The workspace root to replace, or null if none applies.</returns>
  private WorkspaceNode? WorkspaceToReplace(string destination)
  {
    if (SolutionExplorer.Roots is not [var root])
      return null;

    return SameSource(Path.TrimEndingDirectorySeparator(root.Path), Path.TrimEndingDirectorySeparator(destination))
      ? null
      : root;
  }
}
