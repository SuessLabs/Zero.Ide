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

  /// <summary>Gets whether the folder has started loading its physical children.</summary>
  internal bool HasStartedLoading => _loaded || _loading != null;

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

  /// <summary>Rescans a displayed directory while preserving unchanged rows and expanded descendants.</summary>
  /// <param name="changed">Paths reported by the watcher, or null after a buffer overflow.</param>
  /// <param name="canApply">Checks that the workspace is still active and ready for updates.</param>
  /// <param name="removed">Reports a detached row so the explorer can update its selection.</param>
  /// <returns>A task that completes after reconciling the current directory.</returns>
  internal async Task SynchronizeAsync(HashSet<string>? changed, Func<bool> canApply, Action<WorkspaceNode> removed)
  {
    if (_loading != null)
      await _loading;

    var directory = DirectoryPath;
    var entries = await ScanAsync(directory);
    if (entries == null || !canApply() || directory != DirectoryPath)
      return;

    var pending = new Dictionary<string, FileSystemInfo>(StringComparer.Ordinal);
    foreach (var entry in entries)
      pending[entry.FullName] = entry;

    for (var i = Children.Count - 1; i >= 0; i--)
    {
      var child = Children[i];
      if (child.IsPlaceholder || child.PendingFolderParent != null ||
          !ProjectWorkspaceLoader.PathComparer.Equals(System.IO.Path.GetDirectoryName(child.Path), directory))
        continue;

      if (pending.TryGetValue(child.Path, out var entry) && child.IsDirectory == (entry is DirectoryInfo) &&
          (!child.IsDirectory || child.CanExpand == !entry.Attributes.HasFlag(FileAttributes.ReparsePoint)))
      {
        pending.Remove(child.Path);
        continue;
      }

      // Unrelated changes must not remove missing references declared in a manifest.
      if (changed != null && !changed.Contains(child.Path))
        continue;

      removed(child);
      Children.RemoveAt(i);
      if (ProjectFiles != null)
      {
        if (child.IsDirectory)
        {
          foreach (var file in new List<WorkspaceNode>(ProjectFiles.Values))
            if (!file.IsProjectEntry && ProjectWorkspaceLoader.IsWithinDirectory(child.Path, file.Path))
              ProjectFiles.Remove(file.Path);
        }
        else if (!child.IsProjectEntry)
          ProjectFiles.Remove(child.Path);
      }
    }

    foreach (var item in pending.Values)
    {
      if (CreateChild(item) is not { } child)
        continue;

      var index = Children.Count;
      while (index > 0 && Children[index - 1] is { PendingFolderParent: null, IsProjectEntry: false } previous &&
          (previous.IsDirectory == child.IsDirectory
            ? StringComparer.OrdinalIgnoreCase.Compare(previous.Name, child.Name) > 0
            : child.IsDirectory))
        index--;

      Children.Insert(index, child);
    }

    ErrorMessage = string.Empty;
  }

  /// <summary>Creates a physical row using the current project exclusions and language binding.</summary>
  /// <param name="entry">File or directory found on disk.</param>
  /// <returns>The row to display, or null when the item is hidden.</returns>
  private WorkspaceNode? CreateChild(FileSystemInfo entry)
  {
    var root = IsProject ? this : ProjectRoot;
    var path = entry.FullName;
    if (entry.Name == WorkspaceStateStore.SolutionFolder || root?.Items?.Excludes(path) == true)
      return null;

    if (entry is DirectoryInfo)
      return new WorkspaceNode(path, true, !entry.Attributes.HasFlag(FileAttributes.ReparsePoint))
      {
        ProjectRoot = root,
        ProjectFiles = ProjectFiles,
        ShowUnlistedFiles = !IsProject && ShowUnlistedFiles,
      };

    if (ProjectFiles?.TryGetValue(path, out var file) == true)
    {
      if (file.Path != path)
        file.UpdateFilePath(path);

      return file;
    }

    if (root?.Items?.Includes(path) == true)
    {
      var discovered = root.CreateProjectFile!(path);
      root.ProjectFiles![path] = discovered;
      return discovered;
    }

    return !IsProject && ShowUnlistedFiles ? new WorkspaceNode(path, false) : null;
  }

  /// <summary>Enumerates physical children and replaces the loading placeholder on the UI thread.</summary>
  /// <returns>A task that completes after populating the directory.</returns>
  private async Task ReadChildrenAsync()
  {
    var entries = await ScanAsync(Path);
    Children.Clear();
    if (entries == null)
      return;

    foreach (var entry in entries)
      if (CreateChild(entry) is { } child)
        Children.Add(child);

    _loaded = true;
    ErrorMessage = string.Empty;
  }

  /// <summary>Reads and sorts one directory off the UI thread without traversing directory links.</summary>
  /// <param name="directory">Absolute directory to enumerate.</param>
  /// <returns>Directories followed by files, or null if the directory is unavailable.</returns>
  private async Task<FileSystemInfo[]?> ScanAsync(string directory)
  {
    try
    {
      return await Task.Run(() =>
      {
        var entries = new DirectoryInfo(directory).GetFileSystemInfos();
        Array.Sort(entries, static (left, right) =>
        {
          var comparison = (right is DirectoryInfo).CompareTo(left is DirectoryInfo);
          return comparison != 0 ? comparison : StringComparer.OrdinalIgnoreCase.Compare(left.FullName, right.FullName);
        });

        return entries;
      });
    }
    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
    {
      ErrorMessage = ex.Message;
      return null;
    }
  }
}
