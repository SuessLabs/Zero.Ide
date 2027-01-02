// Copyright Xeno Innovations, Inc. 2026
// See the LICENSE file in the project root for more information.

using System.Text.Json.Serialization;

namespace Zero.Ide.Services.Workspace;

/// <summary>A solution, project, or folder that was previously opened.</summary>
/// <param name="Path">Absolute path of the workspace manifest or folder.</param>
/// <param name="IsFolder">Whether the path identifies a folder instead of a manifest.</param>
public sealed record RecentWorkspace(string Path, bool IsFolder)
{
  /// <summary>Gets the last path component or the full path for a filesystem root.</summary>
  [JsonIgnore]
  public string Name => System.IO.Path.GetFileName(System.IO.Path.TrimEndingDirectorySeparator(Path)) is { Length: > 0 } name
    ? name : Path;
}
