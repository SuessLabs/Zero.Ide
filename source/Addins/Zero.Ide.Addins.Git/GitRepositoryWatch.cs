// Copyright Xeno Innovations, Inc. 2026
// See the LICENSE file in the project root for more information.

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Threading;
using Lite.EventIpc;

namespace Zero.Ide.Addins.Git;

/// <summary>Identifies repository changes that can be combined in a single notification or subscription.</summary>
[Flags]
internal enum GitChangeKind
{
  /// <summary>Changes to HEAD, local branch references, or packed references.</summary>
  Head = 1,

  /// <summary>Changes to the Git index that records staged content.</summary>
  Index = 2,

  /// <summary>Changes to files or directories outside the Git metadata directories.</summary>
  WorkingTree = 4,

  /// <summary>Remote tracking references or upstream configuration changed.</summary>
  Upstream = 8,

  /// <summary>All change kinds, used when a full refresh may be needed.</summary>
  All = Head | Index | WorkingTree | Upstream,
}

/// <summary>Shares one filesystem watch and local Lite.EventIPC channel per working tree.</summary>
internal sealed class GitRepositoryWatch : IDisposable
{
  private static readonly StringComparison Comparison = OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
  private static readonly StringComparer Paths = OperatingSystem.IsWindows() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal;
  private static readonly Dictionary<string, GitRepositoryWatch> Watches = new(Paths);

  private readonly string _branches;
  private readonly string _commonDir;
  private readonly string _config;
  private readonly Timer _debounce;
  private readonly EventAggregator _events = new();
  private readonly string _gitDir;
  private readonly string _head;
  private readonly string _index;
  private readonly string _packedRefs;
  private readonly string _remotes;
  private readonly string _root;
  private readonly List<FileSystemWatcher> _watchers = [];

  private bool _disposed;
  private GitChangeKind _pending;
  private int _subscribers;
  private int _treeSubscribers;

  /// <summary>Starts monitoring a working tree and any Git metadata stored outside it.</summary>
  /// <param name="root">The absolute path of the working tree root.</param>
  /// <exception cref="IOException">The Git metadata is incomplete or a Git path file cannot be read or parsed.</exception>
  private GitRepositoryWatch(string root)
  {
    _root = root;
    var marker = Path.Combine(root, ".git");
    _gitDir = Directory.Exists(marker) ? marker : ResolvePath(marker, "gitdir: ");

    var common = Path.Combine(_gitDir, "commondir");

    _commonDir = File.Exists(common) ? ResolvePath(common, "") : _gitDir;
    _head = Path.Combine(_gitDir, "HEAD");
    _index = Path.Combine(_gitDir, "index");
    _packedRefs = Path.Combine(_commonDir, "packed-refs");
    _branches = Path.Combine(_commonDir, "refs", "heads");
    _remotes = Path.Combine(_commonDir, "refs", "remotes");
    _config = Path.Combine(_commonDir, "config");

    if (!File.Exists(_head) || !Directory.Exists(Path.Combine(_commonDir, "objects")))
      throw new IOException($"Incomplete Git metadata at {_gitDir}.");

    _debounce = new Timer(Publish);

    try
    {
      Watch(root);

      // Linked worktrees and submodules can store their metadata outside the working tree.
      if (!Within(_commonDir, root))
        Watch(_commonDir);

      if (!Within(_gitDir, root) && !Within(_gitDir, _commonDir))
        Watch(_gitDir);
    }
    catch
    {
      Dispose();
      throw;
    }
  }

  /// <summary>Stops publication and releases the debounce timer and all filesystem watchers.</summary>
  public void Dispose()
  {
    lock (_events)
      _disposed = true;

    _debounce.Dispose();
    foreach (var watcher in _watchers)
      watcher.Dispose();
  }

  /// <summary>Subscribes to changes in the nearest Git working tree, reusing its watch when available.</summary>
  /// <param name="directory">The directory where the search for a Git working tree begins.</param>
  /// <param name="kinds">The change flags that trigger the callback.</param>
  /// <param name="changed">The callback posted to the caller's synchronization context, or the thread pool if none is set.</param>
  /// <returns>A disposable subscription, or <see langword="null"/> if no repository is found or monitoring is unavailable.</returns>
  internal static IDisposable? Subscribe(string directory, GitChangeKind kinds, Action changed)
  {
    try
    {
      for (var folder = new DirectoryInfo(directory); folder is not null; folder = folder.Parent)
      {
        var root = Path.TrimEndingDirectorySeparator(folder.FullName);
        if (!Path.Exists(Path.Combine(root, ".git")))
          continue;

        lock (Watches)
        {
          if (!Watches.TryGetValue(root, out var watch))
            Watches.Add(root, watch = new GitRepositoryWatch(root));

          return new Subscription(watch, kinds, changed);
        }
      }
    }
    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
    {
      Trace.TraceWarning($"Cannot watch Git changes in {directory}: {ex.Message}");
    }

    return null;
  }

  /// <summary>Reads a Git path file and resolves relative paths against its containing directory.</summary>
  /// <param name="file">The path to a <c>.git</c> or <c>commondir</c> file.</param>
  /// <param name="prefix">The required text before the path, or an empty string for a bare path.</param>
  /// <returns>The absolute path of the referenced directory.</returns>
  /// <exception cref="IOException">The file cannot be read, the prefix is missing, or the path is empty.</exception>
  private static string ResolvePath(string file, string prefix)
  {
    using var reader = File.OpenText(file);
    var line = reader.ReadLine();

    if (line is null || !line.StartsWith(prefix, StringComparison.Ordinal) || line.Length == prefix.Length)
      throw new IOException($"Invalid Git path in {file}.");

    return Path.TrimEndingDirectorySeparator(Path.GetFullPath(line[prefix.Length..], Path.GetDirectoryName(file)!));
  }

  /// <summary>Checks directory containment at a path component boundary.</summary>
  /// <param name="path">The absolute path to check.</param>
  /// <param name="directory">The absolute path of the candidate parent directory.</param>
  /// <returns><see langword="true"/> if the path equals the directory or lies beneath it.</returns>
  private static bool Within(string path, string directory) =>
    path.StartsWith(directory, Comparison) &&
    (path.Length == directory.Length || path[directory.Length] == Path.DirectorySeparatorChar || Path.EndsInDirectorySeparator(directory));

  /// <summary>Maps a filesystem path to the repository changes relevant to subscribers.</summary>
  /// <param name="path">The full path reported by the filesystem watcher.</param>
  /// <returns>The applicable change flags, or zero for paths that require no notification.</returns>
  private GitChangeKind Classify(string path)
  {
    if (Paths.Equals(path, _gitDir))
      return GitChangeKind.All;

    if (Within(path, _commonDir) || Within(path, _gitDir))
    {
      // Git writes lock files first, then renames them over the final target.
      if (path.EndsWith(".lock", StringComparison.Ordinal))
        return 0;

      if (Paths.Equals(path, _index))
        return GitChangeKind.Index;

      if (Paths.Equals(path, _config) || Within(path, _remotes))
        return GitChangeKind.Upstream;

      if (Paths.Equals(path, _head) || Paths.Equals(path, _packedRefs) || Within(path, _branches))
        return GitChangeKind.Head;

      return 0;
    }

    return Volatile.Read(ref _treeSubscribers) == 0 ? 0 : GitChangeKind.WorkingTree;
  }

  /// <summary>Queues a change when a file or directory is created, modified, or deleted.</summary>
  /// <param name="sender">The filesystem watcher that raised the event.</param>
  /// <param name="e">The event containing the affected path.</param>
  private void OnChange(object sender, FileSystemEventArgs e) => Queue(Classify(e.FullPath));

  /// <summary>Publishes the pending change flags through Lite.EventIPC and clears the batch.</summary>
  /// <param name="state">Unused timer callback state.</param>
  private void Publish(object? state)
  {
    lock (_events)
    {
      if (_disposed || _pending == 0)
        return;

      _events.Publish(new RepositoryChanged(_pending));
      _pending = 0;
    }
  }

  /// <summary>Combines change flags and restarts the one-shot timer for a 200 ms quiet period.</summary>
  /// <param name="kinds">The change flags to add to the pending batch. Zero is ignored.</param>
  private void Queue(GitChangeKind kinds)
  {
    if (kinds == 0)
      return;

    lock (_events)
    {
      if (_disposed)
        return;

      _pending |= kinds;
      _debounce.Change(200, Timeout.Infinite);
    }
  }

  /// <summary>Starts a recursive filesystem watcher for a working tree or Git metadata directory.</summary>
  /// <param name="directory">The directory to monitor.</param>
  /// <remarks>Renames affect both paths. Watcher errors request a refresh of all change kinds.</remarks>
  private void Watch(string directory)
  {
    var watcher = new FileSystemWatcher(directory)
    {
      IncludeSubdirectories = true,
      NotifyFilter = NotifyFilters.FileName | NotifyFilters.DirectoryName | NotifyFilters.LastWrite,
    };

    _watchers.Add(watcher);
    watcher.Changed += OnChange;
    watcher.Created += OnChange;
    watcher.Deleted += OnChange;
    watcher.Renamed += (_, e) => Queue(Classify(e.OldFullPath) | Classify(e.FullPath));
    watcher.Error += (_, _) => Queue(GitChangeKind.All);
    watcher.EnableRaisingEvents = true;
  }

  /// <summary>Carries one batch of changes on the working tree's Lite.EventIPC channel.</summary>
  /// <param name="Kinds">The combined flags for this batch.</param>
  private sealed record RepositoryChanged(GitChangeKind Kinds);

  /// <summary>Keeps a Lite.EventIPC handler alive for the lifetime of one subscription.</summary>
  private sealed class Subscription : IDisposable
  {
    private readonly Action<RepositoryChanged> _handler;
    private readonly bool _tracksTree;
    private readonly GitRepositoryWatch _watch;
    private volatile bool _disposed;

    /// <summary>Registers a filtered callback and captures the current synchronization context.</summary>
    /// <param name="watch">The shared watch that owns the notification channel.</param>
    /// <param name="kinds">The change flags of interest to this subscriber.</param>
    /// <param name="changed">The callback to post when any requested flag matches.</param>
    public Subscription(GitRepositoryWatch watch, GitChangeKind kinds, Action changed)
    {
      _watch = watch;
      var context = SynchronizationContext.Current ?? new SynchronizationContext();
      _handler = notification =>
      {
        if ((notification.Kinds & kinds) != 0)
          context.Post(_ =>
          {
            if (!_disposed)
              changed();
          }, null);
      };

      lock (watch._events)
        watch._events.Subscribe(_handler);
      watch._subscribers++;
      _tracksTree = (kinds & GitChangeKind.WorkingTree) != 0;
      if (_tracksTree)
        Interlocked.Increment(ref watch._treeSubscribers);
    }

    /// <summary>Detaches the callback and releases the shared watch when its last subscriber disconnects.</summary>
    public void Dispose()
    {
      lock (Watches)
      {
        if (_disposed)
          return;

        _disposed = true;
        lock (_watch._events)
          _watch._events.Unsubscribe(_handler);

        if (_tracksTree)
          Interlocked.Decrement(ref _watch._treeSubscribers);

        if (--_watch._subscribers == 0)
        {
          Watches.Remove(_watch._root);
          _watch.Dispose();
        }
      }
    }
  }
}
