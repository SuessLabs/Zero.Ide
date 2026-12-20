// Copyright Xeno Innovations, Inc. 2026
// See the LICENSE file in the project root for more information.

using System;
using System.Collections.Generic;
using System.IO;
using System.Xml.Linq;
using Zero.Ide.Models;
using Zero.Ide.Templates;

namespace Zero.Ide.Services;

internal static partial class ProjectWorkspaceLoader
{
  /// <summary>Creates a sibling file and records it in the project without replacing existing files or the startup entry.</summary>
  /// <param name="projectPath">Local project manifest selected in Solution Explorer.</param>
  /// <param name="name">Filename including its extension, without directory components.</param>
  /// <param name="content">Expanded template text.</param>
  /// <returns>The absolute path of the newly added file.</returns>
  internal static string AddProjectFile(string projectPath, string name, string content)
  {
    TemplatePath.Validate(name, singleName: true);
    if (!IsProject(projectPath) || IsManifest(name))
      throw new InvalidDataException("Choose a source or text file for this project.");

    var path = Path.Combine(Path.GetDirectoryName(projectPath)!, name);
    var root = ReadRoot(projectPath, "Project");
    var project = ReadProject(projectPath, root);
    if (PathComparer.Equals(project.EntryPath, path) || new HashSet<string>(project.Files, PathComparer).Contains(path))
      throw new IOException($"'{name}' is already part of the project.");

    var item = new XElement("File", new XAttribute("Path", name));
    if (root.LastNode is XText trailing && string.IsNullOrWhiteSpace(trailing.Value))
      trailing.AddBeforeSelf(new XText("\n  "), item);
    else
      root.Add(item);

    var created = false;
    try
    {
      using (var stream = new FileStream(path, FileMode.CreateNew, FileAccess.Write))
      {
        created = true;
        using var writer = new StreamWriter(stream);
        writer.Write(content);
      }

      WriteManifest(projectPath, root);
      return path;
    }
    catch
    {
      if (created)
        File.Delete(path);
      throw;
    }
  }

  /// <summary>Creates a solution from Zero projects and loose Zero sources in a folder workspace.</summary>
  /// <param name="folder">The open folder to scan.</param>
  /// <param name="destination">The solution file to write.</param>
  /// <returns>The generated solution workspace.</returns>
  internal static ProjectWorkspace SaveFolderAsSolution(string folder, string destination)
  {
    var root = new XElement("Solution");
    List<string> projects = [];
    List<string> sources = [];

    CollectFiles(folder, insideProject: false);
    projects.Sort(PathComparer);
    sources.Sort(PathComparer);

    foreach (var project in projects)
      root.Add(new XElement("Project", new XAttribute("Path", RelativePath(destination, project))));

    foreach (var source in sources)
      root.Add(new XElement("File", new XAttribute("Path", RelativePath(destination, source))));

    var workspace = LoadSolution(destination, root);
    WriteManifest(destination, root);
    return workspace;

    void CollectFiles(string directory, bool insideProject)
    {
      var files = new DirectoryInfo(directory).GetFiles();
      foreach (var file in files)
      {
        if (IsProject(file.Name))
        {
          projects.Add(file.FullName);
          insideProject = true;
        }
      }

      if (!insideProject)
      {
        foreach (var file in files)
        {
          if (HasExtension(file.Name, SourceFileExtensions.Assembly) ||
              HasExtension(file.Name, SourceFileExtensions.Source) ||
              HasExtension(file.Name, SourceFileExtensions.Header))
            sources.Add(file.FullName);
        }
      }

      foreach (var child in new DirectoryInfo(directory).EnumerateDirectories())
      {
        if (child.Name is not (".git" or ".zeroide") && (child.Attributes & FileAttributes.ReparsePoint) == 0)
          CollectFiles(child.FullName, insideProject);
      }
    }
  }

  /// <summary>Validates and saves a project manifest.</summary>
  /// <param name="path">The project file to save.</param>
  /// <returns>The saved project's build settings.</returns>
  internal static ZeroProject SaveProject(string path)
  {
    var root = ReadRoot(path, "Project");
    var project = ReadProject(path, root);
    WriteManifest(path, root);
    return project;
  }

  /// <summary>Saves a solution and rebases its references if the destination directory changes.</summary>
  /// <param name="path">The current solution path.</param>
  /// <param name="destination">The destination path, or the same path to save in place.</param>
  /// <returns>The saved solution workspace.</returns>
  internal static ProjectWorkspace SaveSolution(string path, string destination)
  {
    var root = ReadRoot(path, "Solution");
    if (!PathComparer.Equals(Path.GetDirectoryName(path), Path.GetDirectoryName(destination)))
    {
      var directory = Path.GetDirectoryName(path)!;
      foreach (var item in SolutionReferences(root))
        item.SetAttributeValue("Path", RelativePath(destination, ResolvePath(directory, Required(item, "Path"))));

      if (root.Attribute(StartupProjectAttribute) is not null)
      {
        var startup = ResolvePath(directory, Required(root, StartupProjectAttribute));
        root.SetAttributeValue(StartupProjectAttribute, RelativePath(destination, startup));
      }
    }

    var workspace = LoadSolution(destination, root);
    WriteManifest(destination, root);
    return workspace;
  }

  /// <summary>Saves the startup project and returns the resolved build settings.</summary>
  /// <param name="solutionPath">The open solution file.</param>
  /// <param name="projectPath">The absolute path of a project listed in the solution.</param>
  /// <returns>The project selected for F5.</returns>
  internal static ZeroProject SaveStartupProject(string solutionPath, string projectPath)
  {
    var root = ReadRoot(solutionPath, "Solution");
    var directory = Path.GetDirectoryName(solutionPath)!;
    foreach (var item in SolutionReferences(root))
    {
      if (item.Name != "Project" || !PathComparer.Equals(projectPath, ResolvePath(directory, Required(item, "Path"))))
        continue;

      var project = ReadProject(projectPath);
      root.SetAttributeValue(StartupProjectAttribute, RelativePath(solutionPath, projectPath));
      WriteManifest(solutionPath, root);
      return project;
    }

    throw new InvalidDataException("The selected startup project is no longer listed in the solution.");
  }

  /// <summary>Converts a referenced file to a portable path relative to its solution.</summary>
  /// <param name="solutionPath">The solution containing the reference.</param>
  /// <param name="filePath">The absolute path to the referenced file.</param>
  /// <returns>The solution-relative path with forward slashes.</returns>
  private static string RelativePath(string solutionPath, string filePath)
  {
    var relative = Path.GetRelativePath(Path.GetDirectoryName(solutionPath)!, filePath);
    if (Path.IsPathRooted(relative))
      throw new IOException("Save the solution on the same drive as its referenced files.");

    return relative.Replace(Path.DirectorySeparatorChar, '/');
  }

  /// <summary>Enumerates the file and project references in a solution and its folders.</summary>
  /// <param name="root">The solution or folder element.</param>
  /// <returns>The declarations with solution-relative file paths.</returns>
  private static IEnumerable<XElement> SolutionReferences(XElement root)
  {
    foreach (var item in root.Elements())
    {
      if (item.Name == "Project" || item.Name == "File")
        yield return item;
      else if (item.Name == "Folder")
      {
        foreach (var child in SolutionReferences(item))
          yield return child;
      }
    }
  }

  /// <summary>Writes a manifest via a temporary file in its destination directory.</summary>
  /// <param name="path">The manifest path to replace.</param>
  /// <param name="root">The validated XML element to write.</param>
  private static void WriteManifest(string path, XElement root, bool overwrite = true)
  {
    var temporary = Path.Combine(Path.GetDirectoryName(path)!, $".{Guid.NewGuid():N}.tmp");
    try
    {
      if (root.Document is { } document)
        document.Save(temporary, SaveOptions.DisableFormatting);
      else
        new XDocument(root).Save(temporary);

      File.Move(temporary, path, overwrite);
    }
    finally
    {
      File.Delete(temporary);
    }
  }
}
