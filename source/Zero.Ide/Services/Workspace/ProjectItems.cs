// Copyright Xeno Innovations, Inc. 2026
// See the LICENSE file in the project root for more information.

using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Enumeration;
using System.Xml.Linq;

namespace Zero.Ide.Services.Workspace;

/// <summary>Resolves implicit project membership and unconditional MSBuild-style removal patterns.</summary>
internal sealed class ProjectItems
{
  private const string CompileElement = "Compile";
  private const string ConditionAttribute = "Condition";
  private const string ContentElement = "Content";
  private const string EmbeddedResourceElement = "EmbeddedResource";
  private const string FileElement = "File";
  private const string FolderElement = "Folder";
  private const string ItemGroupElement = "ItemGroup";
  private const string NoneElement = "None";
  private const string RemoveAttribute = "Remove";

  private readonly string _directory;
  private readonly Func<string, bool> _isManifest;
  private readonly List<string[]> _patterns = [];

  /// <summary>Reads project-relative exclusions without evaluating MSBuild expressions or imports.</summary>
  /// <param name="manifest">Absolute project file path.</param>
  /// <param name="root">Project XML containing the item groups.</param>
  /// <param name="isManifest">Identifies workspace metadata represented by project and solution nodes.</param>
  internal ProjectItems(string manifest, XElement root, Func<string, bool> isManifest)
  {
    _directory = Path.GetDirectoryName(manifest)!;
    _isManifest = isManifest;
    foreach (var item in Removals(root))
      foreach (var spec in Specs(item))
      {
        var parts = Segments(spec);

        // A recursive contents exclusion also hides the now-excluded folder itself.
        if (parts is [.., "**", "*"])
          parts = parts[..^1];

        if (parts.Length > 0)
          _patterns.Add(parts);
      }
  }

  /// <summary>Records an exclusion without removing the physical item.</summary>
  /// <param name="root">Project XML to update.</param>
  /// <param name="relative">Project-relative file or folder path.</param>
  /// <param name="folder">Whether to exclude the entire directory tree.</param>
  internal static void Exclude(XElement root, string relative, bool folder)
  {
    var spec = Escape(relative) + (folder ? "/**" : "");
    var group = new XElement(
      ItemGroupElement,
      new XText("\n    "),
      new XElement(NoneElement, new XAttribute(RemoveAttribute, spec)),
      new XText("\n  "));

    if (root.LastNode is XText trailing && string.IsNullOrWhiteSpace(trailing.Value))
      trailing.AddBeforeSelf(new XText("\n  "), group);
    else
      root.Add(group);
  }

  /// <summary>Gets the unconditional removal items understood by Solution Explorer.</summary>
  /// <param name="root">Project XML to inspect.</param>
  /// <returns>Removal items in document order.</returns>
  internal static IEnumerable<XElement> Removals(XElement root)
  {
    foreach (var group in root.Elements(ItemGroupElement))
    {
      if (group.Attribute(ConditionAttribute) != null)
        continue;

      foreach (var item in group.Elements())
        if (item.Attribute(ConditionAttribute) == null && item.Attribute(RemoveAttribute) != null &&
            item.Name.LocalName is CompileElement or NoneElement or ContentElement or EmbeddedResourceElement or FolderElement or FileElement)
          yield return item;
    }
  }

  /// <summary>Removes an exclusion and discards its group only if no other content remains.</summary>
  /// <param name="item">The removal element to detach.</param>
  internal static void RemoveRule(XElement item)
  {
    var group = item.Parent!;
    item.Remove();
    if (group.HasAttributes)
      return;

    foreach (var node in group.Nodes())
      if (node is not XText text || !string.IsNullOrWhiteSpace(text.Value))
        return;

    group.Remove();
  }

  /// <summary>Restores an explicitly excluded item without widening unrelated wildcard rules.</summary>
  /// <param name="root">Project XML to update.</param>
  /// <param name="relative">Project-relative path being added.</param>
  /// <returns>True if a removal rule was changed.</returns>
  internal static bool Restore(XElement root, string relative)
  {
    var changed = false;
    foreach (var item in new List<XElement>(Removals(root)))
    {
      var specs = new List<string>(Specs(item));
      if (specs.RemoveAll(spec => string.Equals(string.Join('/', Segments(spec)), Escape(relative),
            OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal)) == 0)
        continue;

      changed = true;
      if (specs.Count > 0)
        item.SetAttributeValue(RemoveAttribute, string.Join(';', specs));
      else
        RemoveRule(item);
    }

    return changed;
  }

  /// <summary>Keeps literal directory prefixes in removal rules aligned with folder moves.</summary>
  /// <param name="root">Project XML to update.</param>
  /// <param name="from">Original project-relative directory.</param>
  /// <param name="to">New project-relative directory.</param>
  /// <returns>True if at least one exclusion moved with the folder.</returns>
  internal static bool RetargetFolder(XElement root, string from, string to)
  {
    var changed = false;
    var prefix = Escape(from) + "/";
    foreach (var item in Removals(root))
    {
      var specs = Specs(item);
      var moved = false;
      for (var i = 0; i < specs.Length; i++)
      {
        var normalized = string.Join('/', Segments(specs[i]));
        if (!normalized.StartsWith(prefix, OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal))
          continue;

        specs[i] = Escape(to) + "/" + normalized[prefix.Length..];
        moved = true;
      }

      if (moved)
      {
        item.SetAttributeValue(RemoveAttribute, string.Join(';', specs));
        changed = true;
      }
    }

    return changed;
  }

  /// <summary>Enumerates local files and directories, including hidden items, without following directory links.</summary>
  /// <param name="recursive">Whether to descend into visible subdirectories.</param>
  /// <returns>Visible physical entries beneath the project directory.</returns>
  internal IEnumerable<FileSystemInfo> Discover(bool recursive)
  {
    var pending = new Stack<DirectoryInfo>();
    pending.Push(new DirectoryInfo(_directory));
    var options = new EnumerationOptions { AttributesToSkip = 0, IgnoreInaccessible = true };
    while (pending.TryPop(out var directory))
    {
      FileSystemInfo[] entries;
      try
      {
        entries = directory.GetFileSystemInfos("*", options);
      }
      catch (DirectoryNotFoundException)
      {
        continue;
      }

      foreach (var item in entries)
      {
        if (Excludes(item.FullName))
          continue;

        if (item is DirectoryInfo folder)
        {
          if (recursive && !item.Attributes.HasFlag(FileAttributes.ReparsePoint))
            pending.Push(folder);
        }
        else if (_isManifest(item.FullName))
          continue;

        yield return item;
      }
    }
  }

  /// <summary>Checks a file or any ancestor against the project's removal patterns.</summary>
  /// <param name="path">Absolute file or folder path.</param>
  /// <returns>True if the item is excluded from the project tree.</returns>
  internal bool Excludes(string path)
  {
    if (_patterns.Count == 0 && !path.Contains(WorkspaceStateStore.SolutionFolder, StringComparison.OrdinalIgnoreCase))
      return false;

    var parts = Segments(Path.GetRelativePath(_directory, path));
    return Array.Exists(parts, part => ProjectWorkspaceLoader.PathComparer.Equals(part, WorkspaceStateStore.SolutionFolder)) ||
      _patterns.Exists(pattern => Matches(pattern, parts));
  }

  /// <summary>Checks automatic membership without requiring the file to exist yet.</summary>
  /// <param name="path">Absolute file path.</param>
  /// <returns>True for local, non-manifest files allowed by the project.</returns>
  internal bool Includes(string path) =>
    ProjectWorkspaceLoader.IsWithinDirectory(_directory, path) && !_isManifest(path) && !Excludes(path);

  /// <summary>Escapes characters with special meaning in an MSBuild item list.</summary>
  /// <param name="path">Literal relative path.</param>
  /// <returns>A single item specification.</returns>
  private static string Escape(string path) => path.Replace("%", "%25").Replace(";", "%3B");

  /// <summary>Matches component wildcards and recursive double stars, including excluded parent directories.</summary>
  /// <param name="pattern">Path pattern components.</param>
  /// <param name="path">Relative path components.</param>
  /// <returns>True when the pattern selects the item or a parent folder.</returns>
  private static bool Matches(string[] pattern, string[] path)
  {
    if (pattern.Length == 0)
      return false;

    int p = 0, i = 0, star = -1, retry = 0;
    while (p < pattern.Length)
    {
      if (pattern[p] == "**")
      {
        star = p++;
        retry = i;
      }
      else if (i < path.Length && FileSystemName.MatchesSimpleExpression(
        Uri.UnescapeDataString(pattern[p]), path[i], ignoreCase: OperatingSystem.IsWindows()))
      {
        p++;
        i++;
      }
      else if (star >= 0 && retry < path.Length)
      {
        p = star + 1;
        i = ++retry;
      }
      else
        return false;
    }

    return true;
  }

  /// <summary>Normalizes Windows and Unix separators and redundant current-directory components.</summary>
  /// <param name="path">A relative path or pattern.</param>
  /// <returns>Path components in order.</returns>
  private static string[] Segments(string path) =>
    Array.FindAll(path.Split(['/', '\\'], StringSplitOptions.RemoveEmptyEntries), part => part != ".");

  /// <summary>Splits a removal list before decoding escaped filenames.</summary>
  /// <param name="item">An item carrying a Remove attribute.</param>
  /// <returns>Individual nonempty path patterns.</returns>
  private static string[] Specs(XElement item) =>
    item.Attribute(RemoveAttribute)!.Value.Split(';', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
}
