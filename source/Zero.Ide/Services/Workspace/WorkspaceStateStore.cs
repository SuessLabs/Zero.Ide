// Copyright Xeno Innovations, Inc. 2026
// See the LICENSE file in the project root for more information.

using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;

namespace Zero.Ide.Services.Workspace;

/// <summary>Stores a one-based caret and pixel offsets independently of recycled editor views.</summary>
internal readonly record struct EditorPosition(int Line, int Column, double Horizontal, double Vertical);

/// <summary>Describes a saved workspace without copying source text into its history.</summary>
internal sealed record WorkspaceState(string Path, string Configuration, List<WorkspaceTab> Tabs,
  string? Active, List<string> Expanded, DockState? Layout);

/// <summary>Identifies a file and its last editor position.</summary>
internal sealed record WorkspaceTab(string Path, EditorPosition Position);

/// <summary>Records the dock tree using stable tool keys and paths instead of serializing live view models.</summary>
internal sealed record DockState(string Kind, string? Id, double? Size, int Alignment, string? Active, List<DockState> Children)
{
  /// <summary>Maps auto-hidden tool IDs to the edge where they were pinned.</summary>
  public Dictionary<string, int>? Pinned { get; init; }
}

/// <summary>Records unsaved buffers for a single IDE instance.</summary>
internal sealed record RecoveryState(string? Workspace, List<RecoveryTab> Tabs);

/// <summary>Includes the disk baseline so recovery never silently applies edits to a different version.</summary>
internal sealed record RecoveryTab(string? Path, string Name, string Text, byte[]? Baseline, EditorPosition Position);

/// <summary>Persists atomic local snapshots and isolates recovery files belonging to concurrently running IDE instances.</summary>
public sealed class WorkspaceStateStore : IDisposable
{
  public const string WorkspacesFolder = "Workspaces";
  private readonly string _directory;
  private readonly object _gate = new();
  private readonly string _instance;
  private RecoveryState? _lastRecovery;
  private byte[]? _lastSession;
  private FileStream? _lease;
  private Task _writes = Task.CompletedTask;

  /// <summary>Creates the user-local state store without touching project directories.</summary>
  /// <param name="directory">Private directory beside the IDE settings file.</param>
  public WorkspaceStateStore(string directory)
  {
    _directory = Path.GetFullPath(directory);
    _instance = Path.Combine(_directory, $"recovery-{Guid.NewGuid():N}.json");
  }

  /// <summary>Releases the journal after all queued disk work completes.</summary>
  public void Dispose()
  {
    lock (_gate)
    {
      try { _writes.GetAwaiter().GetResult(); }
      catch (Exception ex) { System.Diagnostics.Trace.TraceWarning(ex.Message); }

      _lease?.Dispose();
      _lease = null;
    }
  }

  /// <summary>Claims abandoned journals, skipping live instances and retaining corrupt files for manual recovery.</summary>
  internal IEnumerable<(string File, RecoveryState State, FileStream Lease)> Abandoned()
  {
    if (!Directory.Exists(_directory))
      yield break;

    foreach (var file in Directory.EnumerateFiles(_directory, "recovery-*.json"))
    {
      if (file == _instance)
        continue;

      FileStream? lease = null;
      RecoveryState? state;
      try
      {
        lease = Acquire(file);
        state = JsonSerializer.Deserialize<RecoveryState>(File.ReadAllBytes(file));
      }
      catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
      {
        lease?.Dispose();
        continue;
      }

      if (state?.Tabs is { Count: > 0 })
        yield return (file, state, lease);
      else
        lease.Dispose();
    }
  }

  /// <summary>Reads a previously saved session by normalized absolute workspace path.</summary>
  /// <param name="path">Manifest or folder being reopened.</param>
  internal async Task<WorkspaceState?> LoadAsync(string path)
  {
    var file = SessionFile(path);
    if (!File.Exists(file))
      return null;

    var state = JsonSerializer.Deserialize<WorkspaceState>(await File.ReadAllBytesAsync(file));
    return state is { Tabs: not null, Expanded: not null } &&
      ProjectWorkspaceLoader.PathComparer.Equals(state.Path, path) ? state : null;
  }

  /// <summary>Commits changed snapshots in submission order without blocking editor input.</summary>
  /// <param name="workspace">Current session, if a workspace is open.</param>
  /// <param name="recovery">Unsaved buffers remaining after the operation.</param>
  internal Task SaveAsync(WorkspaceState? workspace, RecoveryState recovery)
  {
    lock (_gate)
    {
      _writes = _writes.ContinueWith(_ =>
      {
        if (workspace == null && recovery.Tabs.Count == 0 && _lastRecovery == null)
          return;

        Directory.CreateDirectory(_directory);
        if (recovery.Tabs.Count == 0)
        {
          if (_lastRecovery != null)
            File.Delete(_instance);

          _lastRecovery = null;
        }
        else if (!Unchanged(recovery))
        {
          _lease ??= Acquire(_instance);
          byte[]? buffer = null;
          Write(_instance, recovery, ref buffer);
          _lastRecovery = recovery;
        }

        if (workspace != null)
          Write(SessionFile(workspace.Path), workspace, ref _lastSession);
      }, TaskScheduler.Default);
      return _writes;
    }
  }

  /// <summary>Locks only the sidecar so the journal can be atomically replaced.</summary>
  /// <param name="file">Recovery journal to protect.</param>
  private static FileStream Acquire(string file) =>
    new(file + ".lock", FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None, 1, FileOptions.DeleteOnClose);

  /// <summary>Replaces only complete snapshots and avoids rewriting identical data.</summary>
  /// <param name="file">Destination under the local settings directory.</param>
  /// <param name="value">Immutable snapshot captured on the dispatcher.</param>
  /// <param name="last">Previous serialized snapshot.</param>
  private static void Write<T>(string file, T value, ref byte[]? last)
  {
    var data = JsonSerializer.SerializeToUtf8Bytes(value);
    if (data.AsSpan().SequenceEqual(last))
      return;

    var temporary = file + "." + Guid.NewGuid().ToString("N") + ".tmp";
    try
    {
      File.WriteAllBytes(temporary, data);
      File.Move(temporary, file, true);
      last = data;
    }
    finally
    {
      File.Delete(temporary);
    }
  }

  /// <summary>Maps a workspace to a filename that cannot collide with a same-named solution elsewhere.</summary>
  /// <param name="path">Absolute workspace path.</param>
  private string SessionFile(string path)
  {
    var key = OperatingSystem.IsWindows() ? path.ToUpperInvariant() : path;
    return Path.Combine(_directory, Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(key))) + ".json");
  }

  /// <summary>Skips serializing unchanged buffers on idle timer ticks.</summary>
  /// <param name="current">The latest journal snapshot.</param>
  private bool Unchanged(RecoveryState current)
  {
    if (_lastRecovery == null || _lastRecovery.Workspace != current.Workspace || _lastRecovery.Tabs.Count != current.Tabs.Count)
      return false;

    for (var i = 0; i < current.Tabs.Count; i++)
      if (_lastRecovery.Tabs[i] != current.Tabs[i])
        return false;

    return true;
  }
}
