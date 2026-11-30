// Copyright Xeno Innovations, Inc. 2026
// See the LICENSE file in the project root for more information.

using System;
using System.Collections.ObjectModel;
using System.Threading.Tasks;
using Dock.Model.Mvvm.Controls;
using Prism.Commands;
using Zero.Ide.Models;

namespace Zero.Ide.ViewModels;

public sealed class SolutionExplorerViewModel : Tool
{
  private readonly Func<string, Task> _openFile;
  private WorkspaceNode? _renamingNode;
  private WorkspaceNode? _selectedNode;
  private string? _workspacePath;

  /// <summary>Initializes workspace commands and optional file-management actions.</summary>
  /// <param name="openFolder">The shell command that selects a workspace folder.</param>
  /// <param name="openFile">The callback that opens a workspace file in the editor.</param>
  /// <param name="renameFile">The optional callback receiving a file node and its proposed filename to rename the file and update any open document.</param>
  /// <param name="revealFile">The optional callback that reveals a file in the operating system's file manager.</param>
  public SolutionExplorerViewModel(DelegateCommand openFolder, Func<string, Task> openFile,
    Func<WorkspaceNode, string, Task>? renameFile = null, Func<string, Task>? revealFile = null)
  {
    Id = "SolutionExplorer";
    Title = "Solution Explorer";

    CanClose = true;
    CanFloat = true;
    CanPin = true;

    _openFile = openFile;

    CmdOpenFolder = openFolder;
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

  public DelegateCommand CmdRefresh => new(() =>
  {
    if (_workspacePath is not null)
      LoadFolder(_workspacePath);
  });

  /// <summary>Gets the command that starts inline filename editing for the selected workspace file.</summary>
  public DelegateCommand<WorkspaceNode> CmdRenameItem { get; }

  /// <summary>Gets the command that reveals the selected workspace file in the native file manager.</summary>
  public AsyncDelegateCommand<WorkspaceNode> CmdRevealItem { get; }

  public ObservableCollection<WorkspaceNode> Roots { get; } = [];

  /// <summary>Gets the folder currently open in Solution Explorer, if any.</summary>
  internal string? WorkspacePath => _workspacePath;

  /// <summary>Gets or sets the workspace item targeted by the context menu.</summary>
  public WorkspaceNode? SelectedNode { get => _selectedNode; set => SetProperty(ref _selectedNode, value); }

  public void LoadFolder(string path)
  {
    if (_renamingNode is { } node) CancelRename(node);
    _workspacePath = path;
    SelectedNode = null;

    Roots.Clear();
    Roots.Add(new WorkspaceNode(path, true) { IsExpanded = true });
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
}
