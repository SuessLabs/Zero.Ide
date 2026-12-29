// Copyright Xeno Innovations, Inc. 2026
// See the LICENSE file in the project root for more information.

using System.Collections.Generic;
using System.IO;
using Zero.Ide.Extensibility.Build;
using Zero.Ide.Extensibility.Formatting;

namespace Zero.Ide.Services.Workspace;

/// <summary>Contains the resolved build inputs for a Zero project.</summary>
/// <param name="Path">The absolute project file path.</param>
/// <param name="EntryPath">The absolute path of the source to compile.</param>
/// <param name="Options">The include directories and entry label.</param>
internal sealed record ZeroProject(string Path, string EntryPath, ProjectBuildOptions Options)
{
  /// <summary>Gets build options keyed by configuration name.</summary>
  public IReadOnlyDictionary<string, ProjectBuildOptions> Configurations { get; init; } = new Dictionary<string, ProjectBuildOptions>();

  /// <summary>Gets optional project-wide formatting preferences.</summary>
  public CodeFormattingOptions? Formatting { get; init; }

  /// <summary>Gets the implicit membership rules for this manifest.</summary>
  internal required ProjectItems Items { get; init; }

  /// <summary>Gets legacy folder declarations retained for compatibility.</summary>
  internal required IReadOnlySet<string> DeclaredFolders { get; init; }

  /// <summary>Gets explicit sources and links, excluding the entry point and removed paths.</summary>
  internal required IReadOnlySet<string> DeclaredFiles { get; init; }

  /// <summary>Gets visible top-level folders, including empty directories.</summary>
  public IReadOnlyList<string> Folders
  {
    get
    {
      var folders = new HashSet<string>(DeclaredFolders, ProjectWorkspaceLoader.PathComparer);
      foreach (var item in Items.Discover(false))
        if (item is DirectoryInfo)
          folders.Add(item.FullName);

      return [.. folders];
    }
  }

  /// <summary>Enumerates visible files on demand without scanning the whole tree during a build.</summary>
  public IReadOnlyList<string> Files
  {
    get
    {
      var files = new HashSet<string>(DeclaredFiles, ProjectWorkspaceLoader.PathComparer);
      foreach (var item in Items.Discover(true))
        if (item is FileInfo)
          files.Add(item.FullName);

      files.Remove(EntryPath);
      return [.. files];
    }
  }
}
