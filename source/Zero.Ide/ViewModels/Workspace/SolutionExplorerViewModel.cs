// Copyright Xeno Innovations, Inc. 2026
// See the LICENSE file in the project root for more information.

using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.IO;
using System.Threading.Tasks;
using Dock.Model.Mvvm.Controls;
using Prism.Commands;
using Zero.Ide.Extensibility.Formatting;
using Zero.Ide.Models;
using Zero.Ide.Services.Workspace;

namespace Zero.Ide.ViewModels.Workspace;

/// <summary>Manages workspace selection and the commands available in Solution Explorer.</summary>
public sealed class SolutionExplorerViewModel : Tool
{
  private readonly Func<WorkspaceNode, WorkspaceNode, IReadOnlyList<string>, Task>? _dropFiles;
  private readonly Func<string, bool> _isProject;
  private readonly Func<string, Task> _openFile;

  private string? _manifestPath;
  private WorkspaceMonitor? _monitor;
  private WorkspaceNode? _renamingNode;
  private WorkspaceNode? _selectedNode;
  private string? _workspacePath;

  /// <summary>Initializes workspace commands and optional file-management actions.</summary>
  /// <param name="openFolder">The shell command that selects a workspace folder.</param>
  /// <param name="openFile">The callback that opens a workspace file in the editor.</param>
  /// <param name="renameFile">The optional callback receiving a file node and its proposed filename to rename the file and update any open document.</param>
  /// <param name="revealFile">The optional callback that reveals a file in the operating system's file manager.</param>
  /// <param name="openProjectOrFile">The optional command that opens a project, solution, or source file from the picker.</param>
  /// <param name="setStartupProject">The optional callback that persists the selected startup project.</param>
  /// <param name="newFile">The shared File menu command for adding a file to the selected project.</param>
  /// <param name="isProject">Checks a loose file against the registered project formats.</param>
  /// <param name="setStartupFile">Persists a startup source in the selected file's project.</param>
  /// <param name="addExistingFiles">Links selected local files to the current project.</param>
  /// <param name="removeFromProject">Removes the selected reference from its project.</param>
  /// <param name="deleteFile">Confirms deletion before removing a project file from disk.</param>
  /// <param name="dropFiles">Copies local files to a project or one of its physical folders.</param>
  public SolutionExplorerViewModel(
    DelegateCommand openFolder, Func<string, Task> openFile,
    Func<WorkspaceNode, string, Task>? renameFile = null,
    Func<string, Task>? revealFile = null,
    DelegateCommand? openProjectOrFile = null,
    Func<WorkspaceNode, Task>? setStartupProject = null,
    DelegateCommand? newFile = null,
    Func<string, bool>? isProject = null,
    Func<WorkspaceNode, Task>? setStartupFile = null,
    DelegateCommand? addExistingFiles = null,
    DelegateCommand? removeFromProject = null,
    DelegateCommand? deleteFile = null,
    Func<WorkspaceNode, WorkspaceNode, IReadOnlyList<string>, Task>? dropFiles = null)
  {
    Id = "SolutionExplorer";
    Title = "Solution Explorer";

    CanClose = true;
    CanFloat = true;
    CanPin = true;

    _openFile = openFile;
    _dropFiles = dropFiles;
    _isProject = isProject ?? (path => Addins.AddinHost.Default.Workspaces.IsProject(path));

    CmdAddExistingFiles = addExistingFiles;
    CmdRemoveFromProject = removeFromProject;
    CmdDeleteFile = deleteFile;
    CmdNewFile = newFile;
    CmdOpenFolder = openFolder;
    CmdOpenProjectOrFile = openProjectOrFile;
    CmdRefresh = new AsyncDelegateCommand(async () =>
    {
      if (_manifestPath is { } manifest)
        await _openFile(manifest);
      else if (_workspacePath is { } folder)
        LoadFolder(folder);
    });

    CmdOpenItem = new AsyncDelegateCommand<WorkspaceNode>(
      async node => await (OpenTextFile ?? _openFile)(node.Path), node => IsFile(node) || node?.IsProject == true);
    CmdRenameItem = new DelegateCommand<WorkspaceNode>(BeginRename, node => renameFile is not null && (IsFile(node) || CanEditFolder(node)));

    CmdCommitRename = new AsyncDelegateCommand<WorkspaceNode>(async node =>
    {
      if (!node.IsRenaming)
        return;

      var name = node.RenameText;
      CancelRename(node);
      if (node.PendingFolderParent is { } parent)
        await CreateFolder!(parent, name);
      else
        await renameFile!(node, name);
    }, node => node?.PendingFolderParent != null
      ? CreateFolder != null
      : renameFile != null && (IsFile(node) || CanEditFolder(node)));

    CmdCancelRename = new DelegateCommand<WorkspaceNode>(CancelRename);

    CmdRevealItem = new AsyncDelegateCommand<WorkspaceNode>(
      async node => await revealFile!(node.Path),
      node => revealFile is not null && (IsFile(node) || node?.IsProject == true));

    CmdSetStartupFile = new AsyncDelegateCommand<WorkspaceNode>(
      async node => await setStartupFile!(node),
      node => setStartupFile is not null && node?.CanBeStartupFile == true)
      .ObservesProperty(() => SelectedNode);

    CmdSetStartupProject = new AsyncDelegateCommand<WorkspaceNode>(
      async node => await setStartupProject!(node),
      node => setStartupProject is not null && SolutionPath is not null && node is { IsProject: true })
      .ObservesProperty(() => SelectedNode);
  }

  /// <summary>Gets whether existing files can be added at the current selection.</summary>
  public bool CanAddExistingFiles => CmdAddExistingFiles != null && SelectedNode is { IsProject: true };

  /// <summary>Gets whether the selection can receive a new file.</summary>
  public bool CanAddFile => CmdNewFile != null && SelectedNode is { IsProject: true };

  /// <summary>Gets whether a solution or standalone project is open, regardless of the selected tree item.</summary>
  public bool CanCloseManifest => _manifestPath is not null && Roots.Count > 0;

  /// <summary>Shows Delete for a project file or an editable physical folder.</summary>
  public bool CanDeleteItem => IsProjectFileSelected || CanEditFolder(SelectedNode);

  /// <summary>Gets whether the selected row represents a writable folder location.</summary>
  public bool CanNewFolder => CmdNewFolder != null && SelectedNode is { } target &&
    (target.IsProject || target.CanExpand && (IsFolderOpen || IsLocalFolder(target)));

  /// <summary>Gets whether the selection can be excluded while keeping its contents on disk.</summary>
  public bool CanRemoveItem => IsProjectFileSelected ||
    (SelectedNode is { IsDirectory: true, ProjectRoot: { } project } folder && IsLocal(project, folder.Path));

  /// <summary>Gets whether a folder can be saved as a new solution.</summary>
  public bool CanSaveFolderAsSolution => IsFolderOpen;

  /// <summary>Gets whether the selected file can be used as the startup source.</summary>
  public bool CanSetStartupFile => SelectedNode?.CanBeStartupFile == true;

  /// <summary>Gets whether the selected project belongs to an open solution.</summary>
  public bool CanSetStartupProject => SelectedNode is { IsProject: true } && SolutionPath is not null;

  /// <summary>Gets the close command label for the root manifest.</summary>
  public string CloseManifestHeader => SolutionPath is not null ? "Close Solution" : "Close Project";

  /// <summary>Gets the command that adds existing files to the project.</summary>
  public DelegateCommand? CmdAddExistingFiles { get; }

  /// <summary>Gets the command that discards the inline filename without changing the underlying file.</summary>
  public DelegateCommand<WorkspaceNode> CmdCancelRename { get; }

  /// <summary>Gets the command that commits the inline filename through the shell's validated rename operation.</summary>
  public AsyncDelegateCommand<WorkspaceNode> CmdCommitRename { get; }

  /// <summary>Gets the command that removes the current item from the project.</summary>
  public DelegateCommand? CmdDeleteFile { get; }

  /// <summary>Gets the shell command for adding a file to the selected project.</summary>
  public DelegateCommand? CmdNewFile { get; }

  /// <summary>Starts inline creation of a child folder under the selection.</summary>
  public DelegateCommand? CmdNewFolder { get; init; }

  /// <summary>Gets the command that opens a workspace folder.</summary>
  public DelegateCommand CmdOpenFolder { get; }

  /// <summary>Gets the command that opens the selected workspace file in an editor tab.</summary>
  public AsyncDelegateCommand<WorkspaceNode> CmdOpenItem { get; }

  /// <summary>Gets the optional command for opening a solution, project, or source file.</summary>
  public DelegateCommand? CmdOpenProjectOrFile { get; }

  /// <summary>Gets the command that opens the selected project's properties.</summary>
  public DelegateCommand? CmdProjectProperties { get; init; }

  /// <summary>Gets the command that refreshes the current data.</summary>
  public AsyncDelegateCommand CmdRefresh { get; }

  /// <summary>Gets the command that removes project membership without deleting the file.</summary>
  public DelegateCommand? CmdRemoveFromProject { get; }

  /// <summary>Gets the command that starts inline filename editing for the selected workspace file.</summary>
  public DelegateCommand<WorkspaceNode> CmdRenameItem { get; }

  /// <summary>Gets the command that reveals the selected workspace file in the native file manager.</summary>
  public AsyncDelegateCommand<WorkspaceNode> CmdRevealItem { get; }

  /// <summary>Gets the command that sets a workspace node as the startup file.</summary>
  public AsyncDelegateCommand<WorkspaceNode> CmdSetStartupFile { get; }

  /// <summary>Gets the command that makes a solution project the F5 target.</summary>
  public AsyncDelegateCommand<WorkspaceNode> CmdSetStartupProject { get; }

  /// <summary>Gets whether the open workspace is a folder, regardless of the selected tree item.</summary>
  public bool IsFolderOpen => _manifestPath is null && _workspacePath is not null;

  /// <summary>Gets whether a solution or Zero project is selected.</summary>
  public bool IsManifestSelected =>
    IsSolutionSelected ||
    SelectedNode is { IsProject: true } ||
    (SelectedNode is { IsDirectory: false, IsPlaceholder: false } file &&
      _isProject(file.Path));

  /// <summary>Indicates whether the current selection is associated with a project file.</summary>
  public bool IsProjectFileSelected => SelectedNode?.ProjectOwner is not null;

  /// <summary>Gets whether the solution root is selected.</summary>
  public bool IsSolutionSelected => SelectedNode is { IsSolution: true };

  /// <summary>Gets the top-level nodes displayed in Solution Explorer.</summary>
  public ObservableCollection<WorkspaceNode> Roots { get; } = [];

  /// <summary>Gets the File menu text for saving the selected solution or project.</summary>
  public string SaveManifestHeader => $"Save {SelectedNode?.Name.Replace("_", "__", StringComparison.Ordinal)}";

  /// <summary>Gets the File menu text for saving a solution under a different name.</summary>
  public string SaveSolutionAsHeader => $"{SaveManifestHeader} as...";

  /// <summary>Gets or sets the workspace item targeted by the context menu.</summary>
  public WorkspaceNode? SelectedNode
  {
    get => _selectedNode;
    set
    {
      if (!SetProperty(ref _selectedNode, value))
        return;

      OnPropertyChanged(nameof(ActiveProjectDirectory));
      OnPropertyChanged(nameof(IsSolutionSelected));
      OnPropertyChanged(nameof(IsManifestSelected));
      OnPropertyChanged(nameof(CanSetStartupFile));
      OnPropertyChanged(nameof(CanSetStartupProject));
      OnPropertyChanged(nameof(CanAddFile));
      OnPropertyChanged(nameof(CanNewFolder));
      OnPropertyChanged(nameof(CanAddExistingFiles));
      OnPropertyChanged(nameof(IsProjectFileSelected));
      OnPropertyChanged(nameof(CanDeleteItem));
      OnPropertyChanged(nameof(CanRemoveItem));
      OnPropertyChanged(nameof(SaveManifestHeader));
      OnPropertyChanged(nameof(SaveSolutionAsHeader));
    }
  }

  /// <summary>Resolves project rows, project files, and project folders to the owning manifest directory.</summary>
  internal string? ActiveProjectDirectory
  {
    get
    {
      if (_manifestPath is null || SelectedNode is not { } node || node.IsSolution)
        return _workspacePath;

      var project = node.IsProject ? node : node.ProjectOwner ?? (node.IsDirectory ? FindProject(node) : null);
      return project?.DirectoryPath ?? _workspacePath;
    }
  }

  /// <summary>Persists the confirmed folder name under its original parent.</summary>
  internal Func<WorkspaceNode, string, Task>? CreateFolder { get; init; }

  /// <summary>Gets the shell operation guard used to defer live workspace updates.</summary>
  internal Func<bool> IsWorkspaceBusy { get; init; } = () => false;

  /// <summary>Moves a project file or folder to the requested project directory.</summary>
  internal Func<WorkspaceNode, WorkspaceNode, Task>? MoveItem { get; init; }

  /// <summary>Gets the optional handler that opens a project in the text editor without replacing the workspace.</summary>
  internal Func<string, Task>? OpenTextFile { get; init; }

  /// <summary>Gets the active solution file, if a solution is open.</summary>
  internal string? SolutionPath => Roots.Count > 0 && Roots[0].IsSolution ? _manifestPath : null;

  /// <summary>Captures the solution tree on the UI thread and defers recursive file discovery.</summary>
  /// <param name="receive">Receives the current manifest path and a function that enumerates solution files.</param>
  internal void GetSolution(Action<string?, Func<IEnumerable<string>>> receive)
  {
    var files = new HashSet<string>(ProjectWorkspaceLoader.PathComparer);
    var projects = new List<ProjectItems>();
    if (SolutionPath != null)
      Visit(Roots[0]);

    receive(SolutionPath, Enumerate);

    // Collect explicit files and project membership rules while the UI owns the tree.
    void Visit(Models.WorkspaceNode node)
    {
      if (node.IsProject)
      {
        if (node.ProjectFiles != null)
          files.UnionWith(node.ProjectFiles.Keys);

        if (node.Items != null)
          projects.Add(node.Items);
      }
      else if (!node.IsDirectory)
      {
        files.Add(node.Path);
      }
      else
      {
        // Walk nested solution folders to find projects and loose files.
        foreach (var child in node.Children)
          Visit(child);
      }
    }

    // Combine captured paths with files discovered from each project's rules.
    IEnumerable<string> Enumerate()
    {
      // Include explicit entries even when they link outside a project directory.
      foreach (var path in files)
        yield return path;

      // Apply each project's own membership and exclusion rules.
      foreach (var project in projects)
      {
        // Recursive discovery returns both directory and file entries.
        foreach (var entry in project.Discover(true))
          if (entry is System.IO.FileInfo)
            yield return entry.FullName;
      }
    }
  }

  /// <summary>Gets the folder currently open in Solution Explorer, if any.</summary>
  internal string? WorkspacePath => _workspacePath;

  /// <summary>Loads a folder into the Solution Explorer tree.</summary>
  /// <param name="path">The folder to display.</param>
  public void LoadFolder(string path)
  {
    _manifestPath = null;
    SetRoot(path, new WorkspaceNode(path, true) { IsExpanded = true });
  }

  /// <summary>Inserts an editable draft after the selected directory finishes loading.</summary>
  /// <returns>A task that completes when the folder creation request has been handled.</returns>
  internal async Task BeginNewFolderAsync()
  {
    if (!CanNewFolder || SelectedNode is not { } parent || CreateFolder is null)
      return;

    parent.IsExpanded = true;
    await parent.LoadChildrenAsync();
    if (SelectedNode != parent)
      return;

    var name = "New Folder";
    for (var number = 2; Path.Exists(Path.Combine(parent.DirectoryPath, name)); number++)
      name = $"New Folder ({number})";

    var draft = new WorkspaceNode(Path.Combine(parent.DirectoryPath, name), true, canExpand: false)
    {
      PendingFolderParent = parent,
    };

    parent.Children.Insert(0, draft);
    BeginRename(draft);
  }

  /// <summary>Allows drops on project roots and physical directories while project editing is available.</summary>
  /// <param name="target">Tree row under the pointer, independent of selection.</param>
  /// <returns>True if the destination accepts files.</returns>
  internal bool CanDropFiles(WorkspaceNode target) =>
    CanCloseManifest && _dropFiles is not null && (target.IsProject || target.CanExpand) &&
    CmdAddExistingFiles?.CanExecute() == true;

  /// <summary>Excludes workspace roots, virtual groups, external folders and stale rows.</summary>
  /// <param name="node">Directory selected for rename or deletion.</param>
  /// <returns>True if the selected folder supports editing.</returns>
  internal bool CanEditFolder(WorkspaceNode? node)
  {
    if (node is not { CanExpand: true } || Roots.Count == 0 || node == Roots[0])
      return false;

    var root = IsFolderOpen ? Roots[0] : FindProject(node);
    if (root is null || !IsLocal(root, node.Path))
      return false;

    var relative = Path.GetRelativePath(root.DirectoryPath, node.Path);
    return relative != "." && !Array.Exists(relative.Split(Path.DirectorySeparatorChar),
      part => part.Equals(".git", StringComparison.OrdinalIgnoreCase)) && (!IsFolderOpen || Contains(root));

    bool Contains(WorkspaceNode parent)
    {
      foreach (var child in parent.Children)
        if (child == node || child.CanExpand && Contains(child))
          return true;

      return false;
    }
  }

  /// <summary>Accepts moves only between distinct directories of the same open project.</summary>
  /// <param name="item">Dragged source file or physical folder.</param>
  /// <param name="target">Destination under the pointer.</param>
  /// <returns>True if the move is allowed.</returns>
  internal bool CanMoveItem(WorkspaceNode item, WorkspaceNode target)
  {
    if (MoveItem == null || !CanDropFiles(target) || FindProject(target) is not { } owner ||
        !IsLocal(owner, target.DirectoryPath) || !IsLocal(owner, item.Path) ||
        Path.GetRelativePath(target.DirectoryPath, Path.GetDirectoryName(item.Path)!) == ".")
      return false;

    if (!item.IsDirectory)
      return item.ProjectOwner == owner && owner.ProjectFiles?.GetValueOrDefault(item.Path) == item;

    return CanEditFolder(item) && FindProject(item) == owner &&
      (target.IsProject || CanEditFolder(target)) &&
      !ProjectWorkspaceLoader.IsWithinDirectory(item.Path, target.DirectoryPath);
  }

  /// <summary>Clears the open workspace and its selection.</summary>
  internal void ClearWorkspace()
  {
    _manifestPath = null;
    SetRoot(null, null);
  }

  /// <summary>Resolves the destination in the live tree so stale rows cannot modify another project.</summary>
  /// <param name="target">Project or physical directory receiving the drop.</param>
  /// <param name="paths">Local files supplied by the drag source.</param>
  /// <returns>A task that completes when the file drop is handled.</returns>
  internal Task DropFilesAsync(WorkspaceNode target, IReadOnlyList<string> paths)
  {
    if (paths.Count > 0 && CanDropFiles(target) && FindProject(target) is { } project)
      return _dropFiles!(project, target, paths);

    return Task.CompletedTask;
  }

  /// <summary>Locates the owning project of a live directory row.</summary>
  /// <param name="target">Row to locate.</param>
  /// <returns>The containing project, or null if the target has none.</returns>
  internal WorkspaceNode? FindProject(WorkspaceNode target)
  {
    return Roots.Count == 0 ? null : Visit(Roots[0], null);

    WorkspaceNode? Visit(WorkspaceNode node, WorkspaceNode? owner)
    {
      if (node.IsProject)
        owner = node;

      if (ReferenceEquals(node, target))
        return owner;

      foreach (var child in node.Children)
        if (child.IsDirectory && Visit(child, owner) is { } match)
          return match;

      return null;
    }
  }

  /// <summary>Finds a loaded project by its manifest path.</summary>
  /// <param name="path">The project file to locate.</param>
  /// <returns>The matching project node or null if it is outside the workspace.</returns>
  internal WorkspaceNode? FindProjectByPath(string path) =>
    CanCloseManifest ? FindMatchingProject(Roots[0], node => ProjectWorkspaceLoader.SameSource(node.Path, path)) : null;

  /// <summary>Looks up the formatting preferences for a source file in the active workspace.</summary>
  /// <param name="path">The local source path, or null for an untitled document.</param>
  /// <returns>The first applicable project style, or null to use IDE settings.</returns>
  internal CodeFormattingOptions? FormattingFor(string? path) =>
    path is null || !CanCloseManifest ? null : FindMatchingProject(Roots[0],
      node => node.Formatting != null && (node.ProjectFiles?.ContainsKey(path) == true || node.Items?.Includes(path) == true))?.Formatting;

  /// <summary>Displays a loaded manifest and uses its containing folder as the workspace location.</summary>
  /// <param name="path">The absolute solution or project file path.</param>
  /// <param name="root">The manifest's tree nodes.</param>
  internal void LoadManifest(string path, WorkspaceNode root)
  {
    _manifestPath = path;
    SetRoot(Path.GetDirectoryName(path)!, root);
    SelectedNode = root;
  }

  /// <summary>Marks the startup project in the current tree without changing expansion or selection.</summary>
  /// <param name="project">The project node selected for F5.</param>
  internal void MarkStartupProject(WorkspaceNode project)
  {
    foreach (var root in Roots)
      Mark(root);

    void Mark(WorkspaceNode node)
    {
      if (node.IsProject)
        node.IsStartupProject = ReferenceEquals(node, project);
      else if (!node.CanExpand)
      {
        foreach (var child in node.Children)
          Mark(child);
      }
    }
  }

  /// <summary>Validates the live drop again before invoking the shell.</summary>
  /// <param name="item">Project file or folder to move.</param>
  /// <param name="target">Destination project or folder.</param>
  /// <returns>A task that completes when the move request finishes.</returns>
  internal Task MoveItemAsync(WorkspaceNode item, WorkspaceNode target) =>
    CanMoveItem(item, target) ? MoveItem!(item, target) : Task.CompletedTask;

  /// <summary>Stops filesystem notifications for the previous workspace.</summary>
  internal void StopMonitoring()
  {
    _monitor?.Dispose();
    _monitor = null;
  }

  /// <summary>Searches manifest nodes without descending into project file trees.</summary>
  /// <param name="node">The root of the subtree to inspect.</param>
  /// <param name="matches">The condition a project must satisfy.</param>
  /// <returns>The first matching project, or null if none qualifies.</returns>
  private static WorkspaceNode? FindMatchingProject(WorkspaceNode node, Predicate<WorkspaceNode> matches)
  {
    if (node.IsProject)
      return matches(node) ? node : null;

    foreach (var child in node.Children)
      if (FindMatchingProject(child, matches) is { } match)
        return match;

    return null;
  }

  /// <summary>Determines whether an item represents a real file that supports file actions.</summary>
  /// <param name="node">The selected workspace item, or null when nothing is selected.</param>
  /// <returns>True for files; false for folders, placeholders, and empty selections.</returns>
  private static bool IsFile(WorkspaceNode? node) =>
    node is { IsDirectory: false, IsPlaceholder: false };

  /// <summary>Excludes linked sources and external include directories from internal moves.</summary>
  /// <param name="project">Project defining the boundary.</param>
  /// <param name="path">Path to check against the project directory.</param>
  /// <returns>True if the path belongs to the local project directory.</returns>
  private static bool IsLocal(WorkspaceNode project, string path)
  {
    return ProjectWorkspaceLoader.IsWithinDirectory(project.DirectoryPath, path);
  }

  /// <summary>Starts editing a file or folder name while canceling any previous inline rename.</summary>
  /// <param name="node">The selected file node whose name should be edited.</param>
  private void BeginRename(WorkspaceNode node)
  {
    if (!IsFile(node) && node.PendingFolderParent is null && !CanEditFolder(node))
      return;

    if (_renamingNode is { } previous)
      CancelRename(previous);

    SelectedNode = node;
    _renamingNode = node;
    node.RenameText = node.Name;
    node.IsRenaming = true;
  }

  /// <summary>Closes inline editing and restores the proposed name to the current filename.</summary>
  /// <param name="node">The file node whose proposed rename should be discarded.</param>
  private void CancelRename(WorkspaceNode node)
  {
    node.IsRenaming = false;
    node.RenameText = node.Name;

    if (ReferenceEquals(_renamingNode, node))
      _renamingNode = null;

    if (node.PendingFolderParent is { } parent)
    {
      if (SelectedNode == node)
        SelectedNode = parent;

      parent.Children.Remove(node);
    }
  }

  /// <summary>Checks that a folder belongs to the local project tree.</summary>
  /// <param name="target">Candidate destination row.</param>
  /// <returns>True if the target represents a local folder.</returns>
  private bool IsLocalFolder(WorkspaceNode target) =>
    FindProject(target) is { } project && IsLocal(project, target.Path);

  /// <summary>Selects the nearest surviving parent when a file or subtree disappears.</summary>
  /// <param name="parent">The displayed directory that contained the removed row.</param>
  /// <param name="child">The removed file or directory.</param>
  private void OnChildRemoved(WorkspaceNode parent, WorkspaceNode child)
  {
    if (SelectedNode == child ||
      (child.IsDirectory && SelectedNode is { } selected &&
        ProjectWorkspaceLoader.IsWithinDirectory(child.Path, selected.Path) &&
        (selected.ProjectOwner ?? selected.ProjectRoot) == child.ProjectRoot))
    {
      SelectedNode = parent;
    }
  }

  /// <summary>Replaces the workspace tree and resets selection.</summary>
  /// <param name="directory">The directory used by workspace integrations.</param>
  /// <param name="root">The tree node to display.</param>
  private void SetRoot(string? directory, WorkspaceNode? root)
  {
    if (_renamingNode is { } node)
      CancelRename(node);

    StopMonitoring();
    _workspacePath = directory;
    SelectedNode = null;

    Roots.Clear();
    if (root is not null)
    {
      Roots.Add(root);
      _monitor = new WorkspaceMonitor(root, () => _renamingNode != null || IsWorkspaceBusy(), OnChildRemoved);
    }

    OnPropertyChanged(nameof(ActiveProjectDirectory));
    OnPropertyChanged(nameof(CanCloseManifest));
    OnPropertyChanged(nameof(CloseManifestHeader));
    OnPropertyChanged(nameof(IsFolderOpen));
    OnPropertyChanged(nameof(CanSaveFolderAsSolution));
  }
}
