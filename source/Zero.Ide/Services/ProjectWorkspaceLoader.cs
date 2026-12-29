// Copyright Xeno Innovations, Inc. 2026
// See the LICENSE file in the project root for more information.

using System;
using System.Collections.Generic;
using System.IO;
using System.Xml;
using System.Xml.Linq;
using Zero.Ide.Addins;
using Zero.Ide.Extensibility.Build;
using Zero.Ide.Extensibility.Formatting;
using Zero.Ide.Models;
using Zero.Ide.Templates;

namespace Zero.Ide.Services;

/// <summary>Loads a Zero solution or registered standalone project for Solution Explorer.</summary>
/// <param name="bindings">Project formats discovered in the current add-in registry.</param>
internal sealed partial class ProjectWorkspaceLoader(ProjectBindings bindings, AddinHost? addins = null)
{
  /// <summary>The native solution format owned by the IDE.</summary>
  internal const string SolutionExtension = ".zero";

  private const string XmlAttrPath = "Path";
  private const string XmlAttrStartupProject = "StartupProject";
  private const string XmlRootFile = "File";
  private const string XmlRootFolder = "Folder";
  private const string XmlRootProject = "Project";
  private const string XmlRootSolution = "Solution";
  private static readonly StringComparer PathComparer = OperatingSystem.IsWindows() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal;
  internal AddinHost Addins => addins ?? AddinHost.Default;
  internal ProjectBindings Bindings { get; } = bindings;

  /// <summary>Gets file picker patterns for the native solution and enabled project formats.</summary>
  internal IReadOnlyList<string> ManifestPatterns
  {
    get
    {
      List<string> patterns = ["*" + SolutionExtension];
      foreach (var extension in Bindings.ProjectExtensions)
        patterns.Add("*" + extension);

      return patterns;
    }
  }

  /// <summary>Exposes a physical directory once, even when several files share it.</summary>
  /// <param name="project">Owning project row.</param>
  /// <param name="path">Directory to display.</param>
  /// <param name="include">Whether to show unlisted files from an include directory.</param>
  internal static void AddFolderNode(WorkspaceNode project, string path, bool include = false)
  {
    foreach (var child in project.Children)
      if (child.CanExpand && PathComparer.Equals(child.Path, path))
      {
        child.ShowUnlistedFiles |= include;
        return;
      }

    project.Children.Add(new WorkspaceNode(path, true)
    {
      ProjectFiles = project.ProjectFiles,
      ShowUnlistedFiles = include,
    });
  }

  /// <summary>Compares absolute file paths using the workspace's platform-specific case rules.</summary>
  /// <param name="left">The first path to resolve.</param>
  /// <param name="right">The second path to resolve.</param>
  /// <returns>True when both paths resolve to the same file name.</returns>
  internal static bool SameSource(string left, string right) =>
    PathComparer.Equals(Path.GetFullPath(left), Path.GetFullPath(right));

  /// <summary>Registers a source for lazy folder scans, keeping linked files at the project root.</summary>
  /// <param name="project">Owning project row.</param>
  /// <param name="path">Absolute file path.</param>
  /// <param name="isEntry">Whether the source is the startup file.</param>
  internal void AddFileNode(WorkspaceNode project, string path, bool isEntry = false)
  {
    var file = ProjectFileNode(project, path, isEntry);
    project.ProjectFiles![path] = file;
    var relative = RelativePath(project.Path, path);
    var separator = relative.IndexOf('/');

    if (separator < 0 || relative.StartsWith("../", StringComparison.Ordinal) || !File.Exists(path))
    {
      project.Children.Add(file);
    }
    else
    {
      AddFolderNode(project, Path.Combine(project.DirectoryPath, relative[..separator]));
      AttachToLoadedFolder(project);

      void AttachToLoadedFolder(WorkspaceNode parent)
      {
        foreach (var folder in parent.Children)
        {
          if (!folder.CanExpand)
            continue;

          if (!PathComparer.Equals(folder.Path, Path.GetDirectoryName(path)))
          {
            AttachToLoadedFolder(folder);
            continue;
          }

          for (var i = 0; i < folder.Children.Count; i++)
          {
            if (folder.Children[i].IsPlaceholder)
              return;

            if (PathComparer.Equals(folder.Children[i].Path, path))
            {
              folder.Children[i] = file;
              return;
            }
          }

          folder.Children.Add(file);
          return;
        }
      }
    }
  }

  /// <summary>Identifies a supported solution or project file.</summary>
  /// <param name="path">The file path or name.</param>
  /// <returns>Whether the file is a Zero workspace manifest.</returns>
  internal bool IsManifest(string path) =>
    HasExtension(path, SolutionExtension) || IsProject(path);

  /// <summary>Checks whether the provided path matches an enabled project format.</summary>
  /// <param name="path">Project filename or absolute path.</param>
  internal bool IsProject(string path) =>
    Bindings.Project(Path.GetExtension(path)) != null;

  /// <summary>Reads a manifest and resolves its startup project.</summary>
  /// <param name="path">The solution or project file to open.</param>
  /// <returns>The tree and optional startup project.</returns>
  internal ProjectWorkspace Load(string path)
  {
    path = Path.GetFullPath(path);
    if (IsProject(path))
    {
      var project = ReadProject(path);
      var node = ProjectNode(project);
      node.IsStartupProject = true;
      return new ProjectWorkspace(node, project);
    }

    return LoadSolution(path, ReadRoot(path, XmlRootSolution));
  }

  /// <summary>Checks the XML editor snapshot with the same rules as a project opened from disk.</summary>
  /// <param name="path">The target project path used to resolve relative inputs.</param>
  /// <param name="text">The exact text about to be saved.</param>
  /// <returns>The validated XML root and its resolved project settings.</returns>
  internal (XElement Root, ZeroProject Project) ParseProject(string path, string text)
  {
    using var input = new StringReader(text);
    using var reader = XmlReader.Create(input, new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit });
    var root = ReadRoot(reader, path, XmlRootProject);
    return (root, ReadProject(path, root));
  }

  /// <summary>Creates a workspace node for a project file and sets startup-file metadata when the project type allows the file to be used as startup.</summary>
  /// <param name="project">The project workspace node that owns the file.</param>
  /// <param name="path">The file path to represent as a workspace node.</param>
  /// <param name="isEntry">Indicates whether the file should be marked as the startup file when startup assignment is allowed.</param>
  /// <returns>A file node associated with its declaring project.</returns>
  internal WorkspaceNode ProjectFileNode(WorkspaceNode project, string path, bool isEntry = false)
  {
    var eligible = Bindings.Project(Path.GetExtension(project.Path))?.CanSetStartupFile(path) == true;
    return new WorkspaceNode(path, false)
    {
      ProjectOwner = project,
      CanBeStartupFile = eligible,
      IsProjectEntry = isEntry,
    };
  }

  /// <summary>Reads an entry source and resolves project-relative include directories.</summary>
  /// <param name="path">The project file path.</param>
  /// <returns>The resolved project build settings.</returns>
  internal ZeroProject ReadProject(string path)
  {
    return ReadProject(path, ReadRoot(path, XmlRootProject));
  }

  /// <summary>Delegates entry parsing to the project binding and resolves paths relative to the manifest.</summary>
  /// <param name="path">The project file path.</param>
  /// <param name="root">The validated project element.</param>
  /// <returns>The resolved project build settings.</returns>
  internal ZeroProject ReadProject(string path, XElement root)
  {
    var binding = Bindings.Project(Path.GetExtension(path))
      ?? throw new InvalidDataException($"No project binding is registered for '{Path.GetExtension(path)}'.");

    var entry = binding.ReadEntry(root);
    var directory = Path.GetDirectoryName(path)!;
    var source = ResolvePath(directory, entry.Path);

    List<string> includes = [];

    foreach (var include in entry.IncludeDirectories ?? [])
      includes.Add(ResolvePath(directory, include));

    var sources = new HashSet<string>(PathComparer);

    foreach (var file in root.Elements(XmlRootFile))
      sources.Add(ResolvePath(directory, Required(file, XmlAttrPath)));

    var folders = new HashSet<string>(PathComparer);
    foreach (var folder in root.Elements(XmlRootFolder))
    {
      var relative = TemplatePath.Validate(Required(folder, XmlAttrPath));
      folders.Add(ResolvePath(directory, relative.Split('/')[0]));
    }

    sources.Remove(source);
    var options = new ProjectBuildOptions(includes, entry.Point);
    return new ZeroProject(path, source, options)
    {
      Configurations = ProjectConfigurations.Read(root, directory, options),
      Formatting = root.Element("Formatting") is { } style ? CodeFormattingOptions.Read(style) : null,
      Files = [.. sources],
      Folders = [.. folders],
    };
  }

  /// <summary>Matches a file extension independently of its casing.</summary>
  /// <param name="path">The candidate file path.</param>
  /// <param name="extension">The extension to match, including the dot.</param>
  /// <returns>Whether the file has the requested extension.</returns>
  private static bool HasExtension(string path, string extension) =>
    string.Equals(Path.GetExtension(path), extension, StringComparison.OrdinalIgnoreCase);

  /// <summary>Checks the manifest root and rejects unsupported schema versions.</summary>
  /// <param name="path">The manifest file to read.</param>
  /// <param name="name">The expected root element name.</param>
  /// <returns>The validated root element.</returns>
  private static XElement ReadRoot(string path, string name)
  {
    using var stream = File.OpenRead(path);
    using var reader = XmlReader.Create(stream, new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit });
    return ReadRoot(reader, path, name);
  }

  /// <summary>Checks the manifest root and version while retaining the original XML layout.</summary>
  /// <param name="reader">The XML reader for the manifest.</param>
  /// <param name="path">The manifest path used in diagnostics.</param>
  /// <param name="name">The expected root element name.</param>
  /// <returns>The validated root element.</returns>
  private static XElement ReadRoot(XmlReader reader, string path, string name)
  {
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

  /// <summary>Builds the explorer tree and resolves the explicit or default startup project.</summary>
  /// <param name="path">The solution path used to resolve relative references.</param>
  /// <param name="root">The validated solution element.</param>
  /// <returns>The tree and startup project.</returns>
  private ProjectWorkspace LoadSolution(string path, XElement root)
  {
    var directory = Path.GetDirectoryName(path)!;
    ZeroProject? startup = null;
    WorkspaceNode? startupNode = null;

    var explicitStartup = root.Attribute(XmlAttrStartupProject) is null
      ? null : ResolvePath(directory, Required(root, XmlAttrStartupProject));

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
        else if (item.Name == XmlRootFile || item.Name == XmlRootProject)
        {
          var itemPath = ResolvePath(directory, Required(item, XmlAttrPath));
          if (item.Name == XmlRootProject && IsProject(itemPath))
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
  private WorkspaceNode ProjectNode(ZeroProject project)
  {
    var node = WorkspaceNode.CreateGroup(project.Path, Path.GetFileName(project.Path), []);
    node.IsProject = true;
    node.Formatting = project.Formatting;
    node.ProjectFiles = new(PathComparer);
    AddFileNode(node, project.EntryPath, isEntry: true);

    foreach (var file in project.Files)
      AddFileNode(node, file);

    foreach (var path in project.Folders)
      AddFolderNode(node, path);

    foreach (var path in project.Options.IncludeDirectories)
      AddFolderNode(node, path, include: true);

    return node;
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
  public IReadOnlyDictionary<string, ProjectBuildOptions> Configurations { get; init; } = new Dictionary<string, ProjectBuildOptions>();
  public CodeFormattingOptions? Formatting { get; init; }
  public IReadOnlyList<string> Folders { get; init; } = [];

  public IReadOnlyList<string> Files { get; init; } = [];
}
