// Copyright 2026-2027 Xeno Innovations, Inc.
// See the LICENSE file in the project root for more information.
// File: WorkspaceStateStore.cs

using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading.Tasks;

namespace Zero.Ide.Services.Workspace;

/// <summary>Stores a one-based caret and pixel offsets independently of recycled editor views.</summary>
/// <param name="Line">One-based line containing the caret.</param>
/// <param name="Column">One-based caret column within the line.</param>
/// <param name="Horizontal">Horizontal scroll offset in pixels from the left edge of the document.</param>
/// <param name="Vertical">Vertical scroll offset in pixels from the top of the document.</param>
internal readonly record struct EditorPosition(int Line, int Column, double Horizontal, double Vertical);

/// <summary>Describes a saved workspace without copying source text into its history.</summary>
/// <param name="Path">Absolute path of the solution, standalone project or open folder.</param>
/// <param name="Configuration">Selected build configuration name, such as Debug or Release.</param>
/// <param name="Tabs">File-backed editor tabs to reopen for this workspace.</param>
/// <param name="Active">Absolute path of the active editor file, or null when no file was active.</param>
/// <param name="Expanded">Slash-separated node names from the root to each expanded Solution Explorer branch.</param>
/// <param name="Layout">Root of the saved dock tree, or null to use the default layout.</param>
/// <param name="HasManifest">True for solutions and standalone projects that use .zide/layout.json. Derived from the workspace root and omitted from JSON.</param>
internal sealed record WorkspaceState(string Path, string Configuration, List<WorkspaceTab> Tabs,
  string? Active, List<string> Expanded, DockState? Layout, [property: JsonIgnore] bool HasManifest = false);

/// <summary>Identifies a file and its last editor position.</summary>
/// <param name="Path">Absolute path of the file to reopen.</param>
/// <param name="Position">Caret and scroll offsets to restore after opening the file.</param>
/// <param name="Bookmarks">One-based bookmarked lines, or null for sessions saved before bookmark support.</param>
internal sealed record WorkspaceTab(string Path, EditorPosition Position, List<int>? Bookmarks = null);

/// <summary>Records the dock tree using stable tool keys and paths instead of serializing live view models.</summary>
/// <param name="Kind">Node type used to rebuild the layout (horizontal, vertical, documents, tools or tab).</param>
/// <param name="Id">Editor file path or dockable identifier, or null when the node has no persistent key.</param>
/// <param name="Size">Proportion of the parent dock allocated to this node, or null for automatic sizing.</param>
/// <param name="Alignment">Numeric docking edge for a tool dock, or zero for other nodes.</param>
/// <param name="Active">Key of the selected child, or null when no persistent child was selected.</param>
/// <param name="Children">Visible child nodes in display order, excluding splitters recreated during restoration.</param>
internal sealed record DockState(string Kind, string? Id, double? Size, int Alignment, string? Active, List<DockState> Children)
{
  /// <summary>Maps auto-hidden tool IDs to their numeric docking edges, or null when no pin information was saved.</summary>
  public Dictionary<string, int>? Pinned { get; init; }
}

/// <summary>Records unsaved buffers for a single IDE instance.</summary>
/// <param name="Workspace">Absolute path of the solution, project or folder to reopen, or null for a session without a workspace.</param>
/// <param name="Tabs">Unsaved editor buffers to recover, including untitled documents.</param>
internal sealed record RecoveryState(string? Workspace, List<RecoveryTab> Tabs);

/// <summary>Captures an unsaved document and the disk version its edits were based on.</summary>
/// <param name="Path">Absolute path of the original file, or null for an untitled document.</param>
/// <param name="Name">Display name used to identify the draft during recovery.</param>
/// <param name="Text">Complete editor contents at the last recovery checkpoint.</param>
/// <param name="Baseline">Hash of the last known saved contents. A missing or mismatched hash causes recovery to open a separate copy.</param>
/// <param name="Position">Caret and scroll offsets to restore in the recovered editor.</param>
internal sealed record RecoveryTab(string? Path, string Name, string Text, byte[]? Baseline, EditorPosition Position);

/// <summary>Persists atomic local snapshots and isolates recovery files belonging to concurrently running IDE instances.</summary>
public sealed class WorkspaceStateStore : IDisposable
{
  public const string WorkspacesFolder = "Workspaces";
  internal const string CacheFolder = ".zide";

  private static readonly JsonSerializerOptions LayoutOptions = new() { WriteIndented = true, IndentSize = 2 };
  private readonly string _directory;
  private readonly object _gate = new();
  private readonly string _instance;

  private RecoveryState? _lastRecovery;
  private byte[]? _lastSession;
  private string? _lastSessionFile;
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
  /// <param name="hasManifest">Whether the root is a project or solution manifest.</param>
  internal async Task<WorkspaceState?> LoadAsync(string path, bool hasManifest)
  {
    if (hasManifest)
    {
      var layout = LayoutFile(path);
      if (File.Exists(layout))
      {
        var layouts = ReadLayouts(await File.ReadAllBytesAsync(layout));
        if (layouts.TryGetValue(Path.GetFileName(path), out var saved))
          return saved is { Tabs: not null, Expanded: not null } &&
            ProjectWorkspaceLoader.PathComparer.Equals(saved.Path, path) ? saved with { HasManifest = true } : null;
      }
    }

    // Keep older user-local snapshots readable until the first local checkpoint.
    var file = SessionFile(path);
    if (!File.Exists(file))
      return null;

    var state = JsonSerializer.Deserialize<WorkspaceState>(await File.ReadAllBytesAsync(file));
    return state is { Tabs: not null, Expanded: not null } &&
      ProjectWorkspaceLoader.PathComparer.Equals(state.Path, path) ? state with { HasManifest = hasManifest } : null;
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

        if (recovery.Tabs.Count == 0)
        {
          if (_lastRecovery != null)
            File.Delete(_instance);

          _lastRecovery = null;
        }
        else if (!Unchanged(recovery))
        {
          Directory.CreateDirectory(_directory);
          _lease ??= Acquire(_instance);
          Write(_instance, JsonSerializer.SerializeToUtf8Bytes(recovery));
          _lastRecovery = recovery;
        }

        if (workspace != null)
          SaveSession(workspace);
      }, TaskScheduler.Default);
      return _writes;
    }
  }

  /// <summary>Locks only the sidecar so the journal can be atomically replaced.</summary>
  /// <param name="file">Recovery journal to protect.</param>
  private static FileStream Acquire(string file) =>
    new(file + ".lock", FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None, 1, FileOptions.DeleteOnClose);

  /// <summary>Locates the layout without redirecting writes through a linked metadata folder.</summary>
  /// <param name="path">Absolute project or solution filename.</param>
  private static string LayoutFile(string path)
  {
    var folder = new DirectoryInfo(Path.Combine(Path.GetDirectoryName(path)!, CacheFolder));
    if (folder.LinkTarget != null)
      throw new IOException($"Cannot use a linked session folder: {folder.FullName}");

    return Path.Combine(folder.FullName, "layout.json");
  }

  /// <summary>Matches sibling manifest filenames using the workspace's path comparison rules.</summary>
  /// <param name="data">Contents of the shared layout file.</param>
  private static Dictionary<string, WorkspaceState> ReadLayouts(byte[] data)
  {
    try
    {
      return new(JsonSerializer.Deserialize<Dictionary<string, WorkspaceState>>(data) ?? [], ProjectWorkspaceLoader.PathComparer);
    }
    catch (JsonException)
    {
      // A damaged cache must not prevent future checkpoints.
      return new(ProjectWorkspaceLoader.PathComparer);
    }
  }

  /// <summary>Atomically replaces a snapshot only after the entire write succeeds.</summary>
  /// <param name="file">Destination file.</param>
  /// <param name="data">Serialized snapshot.</param>
  private static void Write(string file, byte[] data)
  {
    var temporary = file + "." + Guid.NewGuid().ToString("N") + ".tmp";
    try
    {
      File.WriteAllBytes(temporary, data);
      File.Move(temporary, file, true);
    }
    finally
    {
      File.Delete(temporary);
    }
  }

  /// <summary>Updates only the current manifest's entry when the captured session changes.</summary>
  /// <param name="workspace">Session captured on the dispatcher.</param>
  private void SaveSession(WorkspaceState workspace)
  {
    var snapshot = JsonSerializer.SerializeToUtf8Bytes(workspace);
    var file = workspace.HasManifest ? LayoutFile(workspace.Path) : SessionFile(workspace.Path);
    if (file == _lastSessionFile && snapshot.AsSpan().SequenceEqual(_lastSession) && File.Exists(file))
      return;

    if (workspace.HasManifest)
    {
      var folder = Directory.CreateDirectory(Path.GetDirectoryName(file)!);
      if (OperatingSystem.IsWindows() && !folder.Attributes.HasFlag(FileAttributes.Hidden))
        folder.Attributes |= FileAttributes.Hidden;

      using var lease = Acquire(file);
      var layouts = File.Exists(file) ? ReadLayouts(File.ReadAllBytes(file)) : new(ProjectWorkspaceLoader.PathComparer);
      layouts[Path.GetFileName(workspace.Path)] = workspace;
      Write(file, JsonSerializer.SerializeToUtf8Bytes(layouts, LayoutOptions));

      // Retire the old snapshot only after migration so clearing .zide resets the session.
      var legacy = SessionFile(workspace.Path);
      if (File.Exists(legacy))
        File.Delete(legacy);
    }
    else
    {
      Directory.CreateDirectory(_directory);
      Write(file, snapshot);
    }

    _lastSession = snapshot;
    _lastSessionFile = file;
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
