// Copyright Xeno Innovations, Inc. 2026
// See the LICENSE file in the project root for more information.

using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.IO;
using System.Threading.Tasks;
using Zero.Ide.Extensibility.Formatting;
using Zero.Ide.Services.Workspace;
using Zero.Ide.ViewModels;

namespace Zero.Ide.Models;

public sealed class WorkspaceNode : ViewModelBase
{
  private string _errorMessage = string.Empty;
  private bool _isExpanded;
  private bool _isProjectEntry;
  private bool _isRenaming;
  private bool _isStartupProject;
  private bool _loaded;
  private Task? _loading;
  private string _name = string.Empty;
  private string _path = string.Empty;
  private string _renameText = string.Empty;

  public WorkspaceNode(string path, bool isDirectory, bool canExpand = true)
  {
    Path = path;
    Name = System.IO.Path.GetFileName(System.IO.Path.TrimEndingDirectorySeparator(path));

    if (Name.Length == 0)
      Name = path;

    IsDirectory = isDirectory;
    CanExpand = isDirectory && canExpand;

    if (CanExpand)
      Children.Add(new WorkspaceNode());
  }

  private WorkspaceNode()
  {
    Path = string.Empty;
    Name = "Loading...";
    IsPlaceholder = true;
  }

  public bool CanExpand { get; }

  public ObservableCollection<WorkspaceNode> Children { get; } = [];

  /// <summary>Gets the tree label, formatting only the active solution as a named solution.</summary>
  public string DisplayName => IsSolution ? $"Solution '{System.IO.Path.GetFileNameWithoutExtension(Name)}'" : Name;

  public string ErrorMessage { get => _errorMessage; private set => SetProperty(ref _errorMessage, value); }

  /// <summary>Gets the file extension for icon selection, or null for physical and virtual folders.</summary>
  public string? FileExtension => IsDirectory && !IsSolution && !IsProject ? null : System.IO.Path.GetExtension(Name);

  public bool IsDirectory { get; }

  public bool IsExpanded
  {
    get => _isExpanded;
    set
    {
      if (SetProperty(ref _isExpanded, value) && value)
        _ = LoadChildrenAsync();
    }
  }

  public bool IsPlaceholder { get; }

  /// <summary>Required entries cannot be removed, even when the binding does not offer startup selection.</summary>
  public bool IsProjectEntry
  {
    get => _isProjectEntry;
    internal set
    {
      if (SetProperty(ref _isProjectEntry, value))
        RaisePropertyChanged(nameof(IsStartupFile));
    }
  }

  /// <summary>Gets or sets whether the filename is being edited inline in the workspace tree.</summary>
  public bool IsRenaming { get => _isRenaming; set => SetProperty(ref _isRenaming, value); }

  /// <summary>Gets whether this source is its project's startup file.</summary>
  public bool IsStartupFile => CanBeStartupFile && IsProjectEntry;

  /// <summary>Gets whether this project is the current build-and-run target.</summary>
  public bool IsStartupProject { get => _isStartupProject; internal set => SetProperty(ref _isStartupProject, value); }

  /// <summary>Gets the name.</summary>
  /// <remarks>Set internally using change notification.</remarks>
  public string Name { get => _name; private set => SetProperty(ref _name, value); }

  /// <summary>Gets the path.</summary>
  public string Path { get => _path; private set => SetProperty(ref _path, value); }

  /// <summary>Gets or sets the proposed filename, including its extension, before the inline rename is committed.</summary>
  public string RenameText { get => _renameText; set => SetProperty(ref _renameText, value); }

  /// <summary>Gets a value indicating whether the file is eligible to be used as the startup file.</summary>
  internal bool CanBeStartupFile { get; init; }

  /// <summary>Creates a source node using the owning project's language binding.</summary>
  internal Func<string, WorkspaceNode>? CreateProjectFile { get; set; }

  /// <summary>Gets the directory represented by a project or folder row.</summary>
  internal string DirectoryPath => IsProject ? System.IO.Path.GetDirectoryName(Path)! : Path;

  internal CodeFormattingOptions? Formatting { get; set; }

  /// <summary>Gets whether this group represents a Zero project.</summary>
  internal bool IsProject { get; set; }

  /// <summary>Gets whether this group represents the open solution.</summary>
  internal bool IsSolution { get; set; }

  /// <summary>Gets or sets the membership rules after a project edit.</summary>
  internal ProjectItems? Items { get; set; }

  /// <summary>Identifies an unsaved folder row and the parent receiving it on confirmation.</summary>
  internal WorkspaceNode? PendingFolderParent { get; init; }

  /// <summary>Shares declared file nodes with lazy directory scans to retain project actions in subfolders.</summary>
  internal Dictionary<string, WorkspaceNode>? ProjectFiles { get; set; }

  /// <summary>The project that declares this source, independent of its location on disk.</summary>
  internal WorkspaceNode? ProjectOwner { get; init; }

  /// <summary>Gets the root carrying the current rules for a lazy project directory.</summary>
  internal WorkspaceNode? ProjectRoot { get; init; }

  /// <summary>Includes and loose folder workspaces also display undeclared files.</summary>
  internal bool ShowUnlistedFiles { get; set; } = true;

  public Task LoadChildrenAsync()
  {
    if (!CanExpand || _loaded)
      return Task.CompletedTask;

    if (_loading is not { IsCompleted: false })
      _loading = ReadChildrenAsync();

    return _loading;
  }

  /// <summary>Updates the file node after its underlying file has been renamed without rebuilding the expanded tree.</summary>
  /// <param name="path">The renamed file's fully qualified path.</param>
  public void UpdateFilePath(string path)
  {
    Path = path;
    Name = System.IO.Path.GetFileName(path);
    RaisePropertyChanged(nameof(DisplayName));
    RaisePropertyChanged(nameof(FileExtension));
  }

  /// <summary>Creates a tree group whose children come from a manifest instead of a directory scan.</summary>
  /// <param name="path">The manifest or directory represented by the group.</param>
  /// <param name="name">The label shown in Solution Explorer.</param>
  /// <param name="children">The manifest's child entries in display order.</param>
  /// <returns>The expanded group node.</returns>
  internal static WorkspaceNode CreateGroup(string path, string name, IEnumerable<WorkspaceNode> children)
  {
    var group = new WorkspaceNode(path, true, canExpand: false) { Name = name, IsExpanded = true };
    foreach (var child in children)
      group.Children.Add(child);

    return group;
  }

  /// <summary>Reloads the drop destination after any pending directory scan finishes.</summary>
  internal async Task RefreshFolderAsync()
  {
    if (_loading is not null)
      await _loading;

    _loaded = false;
    await LoadChildrenAsync();
    IsExpanded = true;
  }

  /// <summary>Enumerates physical children and replaces the loading placeholder on the UI thread.</summary>
  private async Task ReadChildrenAsync()
  {
    try
    {
      // Enumerate only the expanded directory, off the UI thread. Never recurse into links.
      var entries = await Task.Run(() =>
      {
        var items = new List<(string FullName, bool IsDirectory, bool CanExpand, int OriginalIndex)>();
        foreach (var entry in new DirectoryInfo(Path).EnumerateFileSystemInfos())
          items.Add((entry.FullName,
            (entry.Attributes & FileAttributes.Directory) != 0,
            (entry.Attributes & FileAttributes.ReparsePoint) == 0,
            items.Count));

        items.Sort(static (left, right) =>
        {
          int comparison = right.IsDirectory.CompareTo(left.IsDirectory);
          if (comparison == 0)
            comparison = StringComparer.OrdinalIgnoreCase.Compare(left.FullName, right.FullName);

          return comparison != 0 ? comparison : left.OriginalIndex.CompareTo(right.OriginalIndex);
        });
        return items;
      });

      Children.Clear();

      foreach (var entry in entries)
      {
        var root = ProjectRoot;
        if (root?.Items?.Excludes(entry.FullName) == true)
          continue;

        if (!entry.IsDirectory && ProjectFiles?.TryGetValue(entry.FullName, out var file) == true)
        {
          Children.Add(file);
        }
        else if (!entry.IsDirectory && root?.Items?.Includes(entry.FullName) == true)
        {
          var discovered = root.CreateProjectFile!(entry.FullName);
          root.ProjectFiles![entry.FullName] = discovered;
          Children.Add(discovered);
        }
        else if (entry.IsDirectory || ShowUnlistedFiles)
          Children.Add(new WorkspaceNode(entry.FullName, entry.IsDirectory, entry.CanExpand)
          {
            ProjectRoot = entry.IsDirectory ? ProjectRoot : null,
            ProjectFiles = entry.IsDirectory ? ProjectFiles : null,
            ShowUnlistedFiles = ShowUnlistedFiles,
          });
      }

      _loaded = true;
      ErrorMessage = string.Empty;
    }
    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
    {
      Children.Clear();
      ErrorMessage = ex.Message;
    }
  }
}
