// Copyright Xeno Innovations, Inc. 2026
// See the LICENSE file in the project root for more information.

using System;
using System.Collections.Generic;
using System.IO;
using System.Xml;
using System.Xml.Linq;
using Zero.Ide.Extensibility;
using Zero.Ide.Models;

namespace Zero.Ide.Services;

/// <summary>Loads a Zero solution or standalone project for Solution Explorer.</summary>
internal static partial class ProjectWorkspaceLoader
{
  private const string StartupProjectAttribute = "StartupProject";
  private static readonly StringComparer PathComparer = OperatingSystem.IsWindows() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal;

  /// <summary>Identifies a supported solution or project file.</summary>
  /// <param name="path">The file path or name.</param>
  /// <returns>Whether the file is a Zero workspace manifest.</returns>
  internal static bool IsManifest(string path) =>
    HasExtension(path, SourceFileExtensions.Zero) || IsProject(path);

  internal static bool IsProject(string path) =>
    HasExtension(path, SourceFileExtensions.Project) || HasExtension(path, SourceFileExtensions.NsisProject);

  /// <summary>Reads a manifest and resolves its startup project.</summary>
  /// <param name="path">The solution or project file to open.</param>
  /// <returns>The tree and optional startup project.</returns>
  internal static ProjectWorkspace Load(string path)
  {
    path = Path.GetFullPath(path);
    if (IsProject(path))
    {
      var project = ReadProject(path);
      var node = ProjectNode(project);
      node.IsStartupProject = true;
      return new ProjectWorkspace(node, project);
    }

    return LoadSolution(path, ReadRoot(path, "Solution"));
  }

  /// <summary>Matches a file extension independently of its casing.</summary>
  /// <param name="path">The candidate file path.</param>
  /// <param name="extension">The extension to match, including the dot.</param>
  /// <returns>Whether the file has the requested extension.</returns>
  private static bool HasExtension(string path, string extension) =>
    string.Equals(Path.GetExtension(path), extension, StringComparison.OrdinalIgnoreCase);

  /// <summary>Builds the explorer tree and resolves the explicit or default startup project.</summary>
  /// <param name="path">The solution path used to resolve relative references.</param>
  /// <param name="root">The validated solution element.</param>
  /// <returns>The tree and startup project.</returns>
  private static ProjectWorkspace LoadSolution(string path, XElement root)
  {
    var directory = Path.GetDirectoryName(path)!;
    ZeroProject? startup = null;
    WorkspaceNode? startupNode = null;
    var explicitStartup = root.Attribute(StartupProjectAttribute) is null
      ? null : ResolvePath(directory, Required(root, StartupProjectAttribute));

    var children = ReadItems(root);

    if (explicitStartup is not null && startup is null)
      throw new InvalidDataException("StartupProject must refer to a supported project listed in the solution.");

    startupNode?.IsStartupProject = true;
    var solution = WorkspaceNode.CreateGroup(path, Path.GetFileName(path), children);
    solution.IsSolution = true;

    return new ProjectWorkspace(solution, startup);

    /// <summary>Recursively reads a solution folder and its children.</summary>
    List<WorkspaceNode> ReadItems(XElement element)
    {
      List<WorkspaceNode> nodes = [];
      foreach (var item in element.Elements())
      {
        if (item.Name == "Folder")
        {
          var name = Required(item, "Name").Trim('/');
          if (name.Length == 0)
            throw new InvalidDataException("A solution folder must have a name.");

          nodes.Add(WorkspaceNode.CreateGroup(directory, name, ReadItems(item)));
        }
        else if (item.Name == "File" || item.Name == "Project")
        {
          var itemPath = ResolvePath(directory, Required(item, "Path"));
          if (item.Name == "Project" && IsProject(itemPath))
          {
            var project = ReadProject(itemPath);
            var node = ProjectNode(project);
            if (startup is null && (explicitStartup is null || PathComparer.Equals(explicitStartup, itemPath)))
            {
              startup = project;
              startupNode = node;
            }

            nodes.Add(node);
          }
          else
          {
            nodes.Add(new WorkspaceNode(itemPath, false));
          }
        }
      }

      return nodes;
    }
  }

  /// <summary>Displays a project entry file and its include folders in the workspace tree.</summary>
  /// <param name="project">The loaded project.</param>
  /// <returns>The project group node.</returns>
  private static WorkspaceNode ProjectNode(ZeroProject project)
  {
    List<WorkspaceNode> children = [new(project.EntryPath, false)];
    foreach (var file in project.Files)
      children.Add(new WorkspaceNode(file, false));

    foreach (var path in project.Options.IncludeDirectories)
      children.Add(new WorkspaceNode(path, true));

    var node = WorkspaceNode.CreateGroup(project.Path, Path.GetFileName(project.Path), children);
    node.IsProject = true;
    return node;
  }

  /// <summary>Reads an entry source and resolves project-relative include directories.</summary>
  /// <param name="path">The project file path.</param>
  /// <returns>The resolved project build settings.</returns>
  private static ZeroProject ReadProject(string path)
  {
    return ReadProject(path, ReadRoot(path, "Project"));
  }

  /// <summary>Resolves the build inputs in a validated project element.</summary>
  /// <param name="path">The project file path.</param>
  /// <param name="root">The validated project element.</param>
  /// <returns>The resolved project build settings.</returns>
  private static ZeroProject ReadProject(string path, XElement root)
  {
    if (HasExtension(path, SourceFileExtensions.NsisProject))
    {
      var startup = new List<XElement>(root.Elements("Startup"));
      if (startup.Count != 1)
        throw new InvalidDataException("An NSIS project requires exactly one Startup element.");

      var name = ((string?)startup[0].Attribute("Path") ?? startup[0].Value).Trim();
      if (!SourceFileExtensions.IsNsisScript(name))
        throw new InvalidDataException("Startup must point to an .nsi script.");

      var folder = Path.GetDirectoryName(path)!;
      var script = ResolvePath(folder, name);
      var files = new HashSet<string>(PathComparer);

      foreach (var file in root.Elements("File"))
        files.Add(ResolvePath(folder, Required(file, "Path")));

      files.Remove(script);
      return new ZeroProject(path, script, new ProjectBuildOptions([], null)) { Files = [.. files] };
    }

    using var entries = root.Elements("Entry").GetEnumerator();
    if (!entries.MoveNext())
      throw new InvalidDataException($"{Path.GetFileName(path)} must declare one Entry element.");

    var entry = entries.Current;
    if (entries.MoveNext())
      throw new InvalidDataException($"{Path.GetFileName(path)} must declare only one Entry element.");

    var directory = Path.GetDirectoryName(path)!;
    var source = ResolvePath(directory, Required(entry, "Path"));
    if (!HasExtension(source, SourceFileExtensions.Assembly) && !HasExtension(source, SourceFileExtensions.Source))
      throw new InvalidDataException("Entry Path must refer to a .zasm or .zsrc file.");

    List<string> includes = [];
    foreach (var include in root.Elements("IncludeDirectory"))
      includes.Add(ResolvePath(directory, Required(include, "Path")));

    var point = ((string?)entry.Attribute("Point"))?.Trim();
    var sources = new HashSet<string>(PathComparer);

    foreach (var file in root.Elements("File"))
      sources.Add(ResolvePath(directory, Required(file, "Path")));

    sources.Remove(source);
    return new ZeroProject(path, source, new ProjectBuildOptions(includes, string.IsNullOrEmpty(point) ? null : point))
    {
      Files = [.. sources],
    };
  }

  /// <summary>Checks the manifest root and rejects unsupported schema versions.</summary>
  /// <param name="path">The manifest file to read.</param>
  /// <param name="name">The expected root element name.</param>
  /// <returns>The validated root element.</returns>
  private static XElement ReadRoot(string path, string name)
  {
    using var stream = File.OpenRead(path);
    using var reader = XmlReader.Create(stream, new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit });
    var root = XDocument.Load(reader, LoadOptions.PreserveWhitespace).Root;
    if (root is null || root.Name != name)
      throw new InvalidDataException($"{Path.GetFileName(path)} must have a {name} root element.");

    if (root.Attribute("Version") is { Value: not "1" })
      throw new InvalidDataException($"{Path.GetFileName(path)} uses an unsupported format version.");

    return root;
  }

  /// <summary>Gets a nonempty required XML attribute.</summary>
  /// <param name="element">The declaration containing the attribute.</param>
  /// <param name="name">The attribute name.</param>
  /// <returns>The attribute value.</returns>
  private static string Required(XElement element, string name) =>
    ((string?)element.Attribute(name))?.Trim() is { Length: > 0 } value
      ? value
      : throw new InvalidDataException($"{element.Name} requires a {name} attribute.");

  /// <summary>Resolves a path relative to the file that declares it.</summary>
  /// <param name="directory">The directory containing the declaring file.</param>
  /// <param name="path">The path written in the manifest.</param>
  /// <returns>The absolute filesystem path.</returns>
  private static string ResolvePath(string directory, string path)
  {
    path = path.Replace('\\', '/');
    if (Path.IsPathRooted(path) || (path.Length >= 2 && path[1] == ':'))
      throw new InvalidDataException($"Use a relative manifest path for '{path}'.");

    return Path.GetFullPath(path, directory);
  }
}

/// <summary>Contains a loaded manifest's tree and startup project.</summary>
/// <param name="Root">The root node displayed in Solution Explorer.</param>
/// <param name="StartupProject">The default project to build, if present.</param>
internal sealed record ProjectWorkspace(WorkspaceNode Root, ZeroProject? StartupProject);

/// <summary>Contains the resolved build inputs for a Zero project.</summary>
/// <param name="Path">The absolute project file path.</param>
/// <param name="EntryPath">The absolute path of the source to compile.</param>
/// <param name="Options">The include directories and entry label.</param>
internal sealed record ZeroProject(string Path, string EntryPath, ProjectBuildOptions Options)
{
  public IReadOnlyList<string> Files { get; init; } = [];
}
