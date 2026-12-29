// Copyright Xeno Innovations, Inc. 2026
// See the LICENSE file in the project root for more information.

using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using Avalonia.Threading;
using Zero.Ide.Models;

namespace Zero.Ide.Services.Workspace;

/// <summary>Coalesces filesystem notifications for one workspace and refreshes only displayed directories.</summary>
internal sealed class WorkspaceMonitor : IDisposable
{
  private readonly Func<bool> _busy;
  private readonly object _gate = new();
  private readonly Action<WorkspaceNode, WorkspaceNode> _removed;
  private readonly WorkspaceNode _root;
  private readonly Dictionary<string, FileSystemWatcher> _watchers = new(ProjectWorkspaceLoader.PathComparer);
  private HashSet<string> _changes = new(ProjectWorkspaceLoader.PathComparer);
  private bool _disposed;
  private bool _refreshAll;
  private bool _scheduled;

  /// <summary>Starts watching project directories, external includes or the open loose folder.</summary>
  /// <param name="root">The current explorer tree.</param>
  /// <param name="busy">Indicates whether an IDE operation is modifying the workspace.</param>
  /// <param name="removed">Handles selection when a child disappears from its parent.</param>
  internal WorkspaceMonitor(WorkspaceNode root, Func<bool> busy, Action<WorkspaceNode, WorkspaceNode> removed)
  {
    _root = root;
    _busy = busy;
    _removed = removed;
    Watch(root);
  }

  /// <summary>Stops receiving changes and invalidates queued updates from the old workspace.</summary>
  public void Dispose()
  {
    lock (_gate)
      _disposed = true;

    foreach (var watcher in _watchers.Values)
      watcher.Dispose();

    _watchers.Clear();
  }

  /// <summary>Collects both paths of a rename before scheduling a UI update.</summary>
  /// <param name="sender">Watcher that observed the change.</param>
  /// <param name="args">Created, deleted or renamed filesystem entry.</param>
  private void OnChange(object sender, FileSystemEventArgs args)
  {
    lock (_gate)
    {
      if (_disposed || _refreshAll)
        return;

      _changes.Add(args.FullPath);
      if (args is RenamedEventArgs renamed)
        _changes.Add(renamed.OldFullPath);

      Schedule();
    }
  }

  /// <summary>Requests a full scan of loaded folders when notifications may have been lost.</summary>
  /// <param name="sender">Watcher reporting the error.</param>
  /// <param name="args">Filesystem monitoring error.</param>
  private void OnError(object sender, ErrorEventArgs args)
  {
    lock (_gate)
    {
      if (_disposed)
        return;

      _refreshAll = true;
      Schedule();
    }
  }

  /// <summary>Batches changes and serializes updates with UI commands and inline edits.</summary>
  /// <returns>A task that finishes when the pending changes have been applied or the workspace closes.</returns>
  private async Task ProcessAsync()
  {
    while (!_disposed)
    {
      await Task.Delay(120);
      if (_disposed || _busy())
        continue;

      HashSet<string>? changes;
      lock (_gate)
      {
        if (!_refreshAll && _changes.Count == 0)
        {
          _scheduled = false;
          return;
        }

        changes = _refreshAll ? null : _changes;
        _changes = new(ProjectWorkspaceLoader.PathComparer);
        _refreshAll = false;
      }

      var directories = new HashSet<string>(ProjectWorkspaceLoader.PathComparer);
      if (changes != null)
        foreach (var path in changes)
          if (Path.GetDirectoryName(path) is { } parent)
            directories.Add(parent);

      var targets = new List<WorkspaceNode>();
      Collect(_root);
      foreach (var node in targets)
      {
        if (_disposed || _busy())
          break;

        await node.SynchronizeAsync(changes, () => !_disposed && !_busy(), child => _removed(node, child));
      }

      if (!_disposed && _busy())
      {
        lock (_gate)
        {
          if (changes == null)
            _refreshAll = true;
          else
            _changes.UnionWith(changes);
        }
      }

      void Collect(WorkspaceNode node)
      {
        if (node.CanExpand && !node.HasStartedLoading)
          return;

        if ((node.IsProject || node.CanExpand) && (changes == null || directories.Contains(node.DirectoryPath)))
          targets.Add(node);

        foreach (var child in node.Children)
          if (child.IsDirectory)
            Collect(child);
      }
    }
  }

  /// <summary>Queues a single refresh loop for a burst of notifications while holding the event lock.</summary>
  private void Schedule()
  {
    if (_scheduled)
      return;

    _scheduled = true;
    Dispatcher.UIThread.Post(() => _ = ProcessAsync());
  }

  /// <summary>Finds physical roots under virtual solution groups without following directory links.</summary>
  /// <param name="node">Workspace node to inspect.</param>
  private void Watch(WorkspaceNode node)
  {
    if (node.IsProject || node.CanExpand)
    {
      var path = node.DirectoryPath;
      if (!_watchers.ContainsKey(path) && Directory.Exists(path))
      {
        var watcher = new FileSystemWatcher();
        try
        {
          watcher.Path = path;
          watcher.IncludeSubdirectories = true;
          watcher.NotifyFilter = NotifyFilters.FileName | NotifyFilters.DirectoryName;
          watcher.Created += OnChange;
          watcher.Deleted += OnChange;
          watcher.Renamed += OnChange;
          watcher.Error += OnError;
          watcher.EnableRaisingEvents = true;

          _watchers.Add(path, watcher);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or PlatformNotSupportedException)
        {
          // Network drives and unavailable directories can still be refreshed manually.
          watcher.Dispose();
        }
      }

      if (node.IsProject)
        foreach (var child in node.Children)
          if (child.CanExpand && !ProjectWorkspaceLoader.IsWithinDirectory(path, child.Path))
            Watch(child);

      return;
    }

    foreach (var child in node.Children)
      if (child.IsDirectory)
        Watch(child);
  }
}
