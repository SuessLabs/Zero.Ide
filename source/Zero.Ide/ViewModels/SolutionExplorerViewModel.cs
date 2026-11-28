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
  private WorkspaceNode? _selectedNode;
  private string? _workspacePath;

  /// <summary>Initializes workspace commands and optional file-management actions.</summary>
  /// <param name="openFolder">The shell command that selects a workspace folder.</param>
  /// <param name="openFile">The callback that opens a workspace file in the editor.</param>
  /// <param name="renameFile">The optional callback that renames a file and updates any open document.</param>
  /// <param name="revealFile">The optional callback that reveals a file in the operating system's file manager.</param>
  public SolutionExplorerViewModel(DelegateCommand openFolder, Func<string, Task> openFile,
    Func<WorkspaceNode, Task>? renameFile = null, Func<string, Task>? revealFile = null)
  {
    Id = "SolutionExplorer";
    Title = "Solution Explorer";

    CanClose = true;
    CanFloat = true;
    CanPin = true;

    _openFile = openFile;

    CmdOpenFolder = openFolder;
    CmdOpenItem = new AsyncDelegateCommand<WorkspaceNode>(async node => await _openFile(node.Path), IsFile);
    CmdRenameItem = new AsyncDelegateCommand<WorkspaceNode>(async node => await renameFile!(node), node => renameFile is not null && IsFile(node));
    CmdRevealItem = new AsyncDelegateCommand<WorkspaceNode>(async node => await revealFile!(node.Path), node => revealFile is not null && IsFile(node));
  }

  public DelegateCommand CmdOpenFolder { get; }

  /// <summary>Gets the command that opens the selected workspace file in an editor tab.</summary>
  public AsyncDelegateCommand<WorkspaceNode> CmdOpenItem { get; }

  public DelegateCommand CmdRefresh => new(() =>
  {
    if (_workspacePath is not null)
      LoadFolder(_workspacePath);
  });

  /// <summary>Gets the command that prompts for a filename and renames the selected workspace file.</summary>
  public AsyncDelegateCommand<WorkspaceNode> CmdRenameItem { get; }

  /// <summary>Gets the command that reveals the selected workspace file in the native file manager.</summary>
  public AsyncDelegateCommand<WorkspaceNode> CmdRevealItem { get; }

  public ObservableCollection<WorkspaceNode> Roots { get; } = [];

  /// <summary>Gets or sets the workspace item targeted by the context menu.</summary>
  public WorkspaceNode? SelectedNode { get => _selectedNode; set => SetProperty(ref _selectedNode, value); }

  public void LoadFolder(string path)
  {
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
}
