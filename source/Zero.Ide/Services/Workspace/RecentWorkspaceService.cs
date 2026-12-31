// Copyright Xeno Innovations, Inc. 2026
// See the LICENSE file in the project root for more information.

using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Diagnostics;
using System.IO;
using System.Text.Json;
using Zero.Ide.Addins;

namespace Zero.Ide.Services.Workspace;

/// <summary>Tracks the last ten workspaces and optionally stores them between sessions.</summary>
public sealed class RecentWorkspaceService
{
  public const string RecentWorkspacesFile = "recent-workspaces.json";

  /// <summary>Maximum number of recent workspaces retained.</summary>
  private const int Limit = 10;

  private static readonly StringComparer PathComparer =
    OperatingSystem.IsWindows() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal;

  private readonly string? _filePath;
  private readonly ObservableCollection<RecentWorkspace> _items = [];

  /// <summary>Loads previously opened workspaces when a history file is configured.</summary>
  /// <param name="filePath">History file to load and update, or null for in-memory history.</param>
  public RecentWorkspaceService(string? filePath = null)
  {
    Items = new ReadOnlyObservableCollection<RecentWorkspace>(_items);
    _filePath = filePath is null ? null : Path.GetFullPath(filePath);

    if (_filePath is null || !File.Exists(_filePath))
      return;

    try
    {
      var seen = new HashSet<string>(PathComparer);
      foreach (var item in JsonSerializer.Deserialize<RecentWorkspace[]>(File.ReadAllText(_filePath)) ?? [])
      {
        if (item?.Path is not { Length: > 0 } path || !Path.IsPathFullyQualified(path) ||
            (!item.IsFolder && !AddinHost.Default.Workspaces.IsManifest(path)) || !seen.Add(path))
          continue;

        _items.Add(item);
        if (_items.Count == Limit)
          break;
      }
    }
    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
    {
      Trace.TraceWarning($"Could not load recent workspaces: {ex.Message}");
    }
  }

  /// <summary>Gets recent workspaces in most recently opened order.</summary>
  public ReadOnlyObservableCollection<RecentWorkspace> Items { get; }

  /// <summary>Moves the opened workspace to the front of the history and saves the list.</summary>
  /// <param name="path">Workspace manifest or directory to remember.</param>
  /// <param name="isFolder">Whether the path identifies a folder.</param>
  internal void Record(string path, bool isFolder)
  {
    path = Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));
    for (var i = 0; i < _items.Count; i++)
    {
      if (!PathComparer.Equals(_items[i].Path, path))
        continue;

      _items.RemoveAt(i);
      break;
    }

    _items.Insert(0, new RecentWorkspace(path, isFolder));
    if (_items.Count > Limit)
      _items.RemoveAt(Limit);
    Save();
  }

  /// <summary>Removes an entry from the history and saves the remaining items.</summary>
  /// <param name="item">History entry to remove.</param>
  internal void Remove(RecentWorkspace item)
  {
    if (_items.Remove(item))
      Save();
  }

  /// <summary>Writes the history through a temporary file when persistence is enabled.</summary>
  private void Save()
  {
    if (_filePath is null)
      return;

    var temporary = _filePath + "." + Guid.NewGuid().ToString("N") + ".tmp";
    try
    {
      Directory.CreateDirectory(Path.GetDirectoryName(_filePath)!);
      try
      {
        File.WriteAllText(temporary, JsonSerializer.Serialize(_items));
        File.Move(temporary, _filePath, overwrite: true);
      }
      finally
      {
        File.Delete(temporary);
      }
    }
    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
    {
      Trace.TraceWarning($"Could not save recent workspaces: {ex.Message}");
    }
  }
}
