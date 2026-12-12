// Copyright Xeno Innovations, Inc. 2026
// See the LICENSE file in the project root for more information.

using System;
using System.Collections.ObjectModel;
using System.IO;
using System.Threading.Tasks;
using Dock.Model.Mvvm.Controls;
using Prism.Commands;
using Zero.Ide.Models;

namespace Zero.Ide.ViewModels;

public sealed class SolutionExplorerViewModel : Tool
{
  private readonly Func<string, Task> _openFile;
  private string? _manifestPath;
  private WorkspaceNode? _renamingNode;
  private WorkspaceNode? _selectedNode;
  private string? _workspacePath;

  /// <summary>Initializes workspace commands and optional file-management actions.</summary>
  /// <param name="openFolder">The shell command that selects a workspace folder.</param>
  /// <param name="openFile">The callback that opens a workspace file in the editor.</param>
  /// <param name="renameFile">The optional callback receiving a file node and its proposed filename to rename the file and update any open document.</param>
  /// <param name="revealFile">The optional callback that reveals a file in the operating system's file manager.</param>
  /// <param name="openProjectOrFile">The optional command that opens a project, solution, or source file from the picker.</param>
  public SolutionExplorerViewModel(
    DelegateCommand openFolder, Func<string, Task> openFile,
    Func<WorkspaceNode, string, Task>? renameFile = null,
    Func<string, Task>? revealFile = null,
    DelegateCommand? openProjectOrFile = null)
  {
    Id = "SolutionExplorer";
    Title = "Solution Explorer";

    CanClose = true;
    CanFloat = true;
    CanPin = true;

    _openFile = openFile;

    CmdOpenFolder = openFolder;
    CmdOpenProjectOrFile = openProjectOrFile;
    CmdRefresh = new AsyncDelegateCommand(async () =>
    {
      if (_manifestPath is { } manifest)
        await _openFile(manifest);
      else if (_workspacePath is { } folder)
        LoadFolder(folder);
    });

    CmdOpenItem = new AsyncDelegateCommand<WorkspaceNode>(async node => await _openFile(node.Path), IsFile);
    CmdRenameItem = new DelegateCommand<WorkspaceNode>(BeginRename, node => renameFile is not null && IsFile(node));

    CmdCommitRename = new AsyncDelegateCommand<WorkspaceNode>(async node =>
    {
      if (!node.IsRenaming)
        return;

      var name = node.RenameText;
      CancelRename(node);
      await renameFile!(node, name);
    }, node => renameFile is not null && IsFile(node));

    CmdCancelRename = new DelegateCommand<WorkspaceNode>(CancelRename);
    CmdRevealItem = new AsyncDelegateCommand<WorkspaceNode>(
      async node => await revealFile!(node.Path), node => revealFile is not null && IsFile(node));
  }

  /// <summary>Gets the command that discards the inline filename without changing the underlying file.</summary>
  public DelegateCommand<WorkspaceNode> CmdCancelRename { get; }

  /// <summary>Gets the command that commits the inline filename through the shell's validated rename operation.</summary>
  public AsyncDelegateCommand<WorkspaceNode> CmdCommitRename { get; }

  public DelegateCommand CmdOpenFolder { get; }

  /// <summary>Gets the command that opens the selected workspace file in an editor tab.</summary>
  public AsyncDelegateCommand<WorkspaceNode> CmdOpenItem { get; }

  /// <summary>Gets the optional command for opening a solution, project, or source file.</summary>
  public DelegateCommand? CmdOpenProjectOrFile { get; }

  public AsyncDelegateCommand CmdRefresh { get; }

  /// <summary>Gets the command that starts inline filename editing for the selected workspace file.</summary>
  public DelegateCommand<WorkspaceNode> CmdRenameItem { get; }

  /// <summary>Gets the command that reveals the selected workspace file in the native file manager.</summary>
  public AsyncDelegateCommand<WorkspaceNode> CmdRevealItem { get; }

  public ObservableCollection<WorkspaceNode> Roots { get; } = [];

  /// <summary>Gets or sets the workspace item targeted by the context menu.</summary>
  public WorkspaceNode? SelectedNode { get => _selectedNode; set => SetProperty(ref _selectedNode, value); }

  /// <summary>Gets the folder currently open in Solution Explorer, if any.</summary>
  internal string? WorkspacePath => _workspacePath;

  public void LoadFolder(string path)
  {
    _manifestPath = null;
    SetRoot(path, new WorkspaceNode(path, true) { IsExpanded = true });
  }

  /// <summary>Displays a loaded manifest and uses its containing folder as the workspace location.</summary>
  /// <param name="path">The absolute solution or project file path.</param>
  /// <param name="root">The manifest's tree nodes.</param>
  internal void LoadManifest(string path, WorkspaceNode root)
  {
    _manifestPath = path;
    SetRoot(Path.GetDirectoryName(path)!, root);
  }

  /// <summary>Determines whether an item represents a real file that supports file actions.</summary>
  /// <param name="node">The selected workspace item, or null when nothing is selected.</param>
  /// <returns>True for files; false for folders, placeholders, and empty selections.</returns>
  private static bool IsFile(WorkspaceNode? node) =>
    node is { IsDirectory: false, IsPlaceholder: false };

  /// <summary>Starts editing a file's name while canceling any previous inline rename.</summary>
  /// <param name="node">The selected file node whose name should be edited.</param>
  private void BeginRename(WorkspaceNode node)
  {
    if (!IsFile(node))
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
  }

  /// <summary>Replaces the workspace tree and resets selection.</summary>
  /// <param name="directory">The directory used by workspace integrations.</param>
  /// <param name="root">The tree node to display.</param>
  private void SetRoot(string directory, WorkspaceNode root)
  {
    if (_renamingNode is { } node)
      CancelRename(node);

    _workspacePath = directory;
    SelectedNode = null;

    Roots.Clear();
    Roots.Add(root);
  }
}
