// Copyright Xeno Innovations, Inc. 2026
// See the LICENSE file in the project root for more information.

using System;
using System.Collections.Generic;
using System.IO;
using System.Xml.Linq;
using Zero.Ide.Templates;

namespace Zero.Ide.Services.Workspace;

/// <summary>Writes manifest changes for file membership, folder moves, project properties and startup selections.</summary>
internal sealed partial class ProjectWorkspaceLoader
{
  /// <summary>Checks whether a local file belongs to a directory or one of its subdirectories.</summary>
  /// <param name="directory">The candidate parent directory.</param>
  /// <param name="path">The absolute path to the open file.</param>
  /// <returns>Whether the file falls inside the directory.</returns>
  internal static bool IsWithinDirectory(string directory, string path)
  {
    var relative = Path.GetRelativePath(directory, path);
    return
      !Path.IsPathRooted(relative) &&
      relative != ".." &&
      !relative.StartsWith(".." + Path.DirectorySeparatorChar, StringComparison.Ordinal);
  }

  /// <summary>Reads the root of a project manifest from disk.</summary>
  /// <param name="path">Path to the project manifest.</param>
  /// <returns>The validated Project element.</returns>
  internal static XElement ReadProjectRoot(string path) => ReadRoot(path, ProjectElement);

  /// <summary>Validates a batch, optionally copies it and saves the new references together.</summary>
  /// <param name="projectPath">Manifest of the project receiving the files.</param>
  /// <param name="paths">Local source files selected or dropped by the user.</param>
  /// <param name="copyTo">Destination directory for a drop, or null to link the originals in place.</param>
  /// <returns>Paths newly referenced by the project.</returns>
  internal IReadOnlyList<string> AddExistingFiles(string projectPath, IReadOnlyList<string> paths, string? copyTo = null)
  {
    var extensions = new HashSet<string>(ProjectFileExtensions(projectPath), StringComparer.OrdinalIgnoreCase);
    var root = ReadRoot(projectPath, ProjectElement);
    var project = ReadProject(projectPath, root);
    var known = new HashSet<string>(project.DeclaredFiles, PathComparer) { project.EntryPath };
    var changed = false;
    var added = new List<string>();
    var copies = new Dictionary<string, string>(PathComparer);

    foreach (var selection in paths)
    {
      var source = Path.GetFullPath(selection);
      var name = Path.GetFileName(source);
      if (!extensions.Contains(Path.GetExtension(name)))
        throw new InvalidDataException($"This project does not support '{name}'.");

      if (!File.Exists(source))
        throw new FileNotFoundException($"Cannot find '{source}'.");

      var path = source;
      if (copyTo is not null)
      {
        path = Path.Combine(copyTo, TemplatePath.Validate(name, singleName: true));
        if (!PathComparer.Equals(source, path))
        {
          if (Path.Exists(path) || (copies.TryGetValue(path, out var other) && !PathComparer.Equals(other, source)))
            throw new IOException($"Cannot copy '{name}'. A file with that name already exists in the destination or drop.");

          copies[path] = source;
        }
      }

      if (!known.Add(path))
        continue;

      if (File.Exists(path) && project.Items.Includes(path))
        continue;

      changed |= IncludeFile(projectPath, root, path);
      added.Add(path);
    }

    var created = new List<string>();
    try
    {
      foreach (var (destination, source) in copies)
      {
        using var input = File.OpenRead(source);
        using var output = new FileStream(destination, FileMode.CreateNew, FileAccess.Write);
        created.Add(destination);
        input.CopyTo(output);
      }

      if (changed)
        WriteManifest(projectPath, root);

      return added;
    }
    catch
    {
      foreach (var path in created)
        File.Delete(path);
      throw;
    }
  }

  /// <summary>Creates a visible project file without replacing existing files or the startup entry.</summary>
  /// <param name="projectPath">Local project manifest selected in Solution Explorer.</param>
  /// <param name="name">Filename including its extension, without directory components.</param>
  /// <param name="content">Expanded template text.</param>
  /// <returns>The absolute path of the newly added file.</returns>
  internal string AddProjectFile(string projectPath, string name, string content)
  {
    TemplatePath.Validate(name, singleName: true);
    if (!IsProject(projectPath) || IsManifest(name))
      throw new InvalidDataException("Choose a source or text file for this project.");

    var path = Path.Combine(Path.GetDirectoryName(projectPath)!, name);
    var root = ReadRoot(projectPath, ProjectElement);
    var project = ReadProject(projectPath, root);

    if (PathComparer.Equals(project.EntryPath, path) || project.DeclaredFiles.Contains(path) ||
        (File.Exists(path) && project.Items.Includes(path)))
      throw new IOException($"'{name}' is already part of the project.");

    var changed = IncludeFile(projectPath, root, path);

    var created = false;
    try
    {
      using (var stream = new FileStream(path, FileMode.CreateNew, FileAccess.Write))
      {
        created = true;
        using var writer = new StreamWriter(stream);
        var header = root.Element(StandardHeaderElement)?.Value;
        if (!string.IsNullOrEmpty(header) && Bindings.FileType(Path.GetExtension(path)) is not null)
          writer.WriteLine(header.Replace("{FileName}", name, StringComparison.Ordinal));
        writer.Write(content);
      }

      if (changed)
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

  /// <summary>Creates a visible project folder without adding an XML declaration.</summary>
  /// <param name="projectPath">Owning manifest, or null in a folder workspace.</param>
  /// <param name="directory">Selected parent directory.</param>
  /// <param name="name">Single directory name entered by the user.</param>
  /// <returns>The path of the newly created directory.</returns>
  internal string CreateFolder(string? projectPath, string directory, string name)
  {
    var path = Path.Combine(directory, TemplatePath.Validate(name, singleName: true));
    if (!Directory.Exists(directory) || Path.Exists(path))
      throw new IOException("The parent folder is missing or the new name is already in use.");

    if (projectPath != null)
    {
      var root = ReadProjectRoot(projectPath);
      if (new ProjectItems(projectPath, root, IsManifest).Excludes(path))
        throw new InvalidDataException("The new folder is excluded by a project Remove rule.");
    }

    Directory.CreateDirectory(path);
    return path;
  }

  /// <summary>Excludes a local directory and its descendants while preserving their contents.</summary>
  /// <param name="projectPath">Manifest receiving the exclusion.</param>
  /// <param name="path">Absolute directory selected in Solution Explorer.</param>
  /// <returns>The project with the folder exclusion applied.</returns>
  internal ZeroProject ExcludeFolder(string projectPath, string path)
  {
    var root = ReadProjectRoot(projectPath);
    var project = ReadProject(projectPath, root);
    var directory = Path.GetDirectoryName(projectPath)!;
    if (!IsWithinDirectory(directory, path) || SameSource(directory, path) || !Directory.Exists(path))
      throw new InvalidDataException("Select a folder inside the project.");

    if (IsWithinDirectory(path, project.EntryPath))
      throw new InvalidOperationException("The folder contains the required startup file.");

    ProjectItems.Exclude(root, RelativePath(projectPath, path), folder: true);
    var updated = ReadProject(projectPath, root);
    WriteManifest(projectPath, root);
    return updated;
  }

  /// <summary>Gets the source and auxiliary extensions accepted by the selected project.</summary>
  /// <param name="projectPath">Path to the project manifest.</param>
  /// <returns>A list of extensions, including the leading dot, or throws if the project type is unrecognized or has no registered file types.</returns>
  internal IReadOnlyList<string> ProjectFileExtensions(string projectPath)
  {
    var binding = Bindings.Project(Path.GetExtension(projectPath))
      ?? throw new InvalidDataException("Select a registered project.");

    var extensions = new List<string>();
    foreach (var type in binding.FileTypes)
      extensions.Add(type.Extension);

    if (extensions.Count == 0)
      throw new InvalidDataException("This project type has no registered file types.");

    return extensions;
  }

  /// <summary>Removes a source reference and optionally deletes the confirmed file from disk.</summary>
  /// <param name="projectPath">Path to the project manifest.</param>
  /// <param name="sourcePath">Local source file selected for the operation.</param>
  /// <param name="deleteFromDisk">Whether to delete the file as well as removing its project reference.</param>
  /// <returns>The updated project with the specified source removed.</returns>
  internal ZeroProject RemoveProjectFile(string projectPath, string sourcePath, bool deleteFromDisk = false)
  {
    if (deleteFromDisk && IsManifest(sourcePath))
      throw new InvalidDataException("Cannot delete a project or solution as a source file.");

    var root = ReadRoot(projectPath, ProjectElement);
    var project = ReadProject(projectPath, root);

    if (PathComparer.Equals(project.EntryPath, sourcePath))
      throw new InvalidDataException("Choose another startup file before removing the current entry.");

    var directory = Path.GetDirectoryName(projectPath)!;
    var removed = false;
    foreach (var file in new List<XElement>(root.Elements(FileElement)))
    {
      if (!PathComparer.Equals(ResolvePath(directory, Required(file, PathAttribute)), sourcePath))
        continue;

      if (file.PreviousNode is XText indent && string.IsNullOrWhiteSpace(indent.Value))
        indent.Remove();

      file.Remove();
      removed = true;
    }

    var local = project.Items.Includes(sourcePath);
    if (!removed && (!local || !File.Exists(sourcePath)))
      throw new InvalidDataException("The selected file is no longer part of this project.");

    if (!deleteFromDisk && local)
      ProjectItems.Exclude(root, RelativePath(projectPath, sourcePath), folder: false);

    if (deleteFromDisk && !removed)
    {
      File.Delete(sourcePath);
      return project;
    }

    var updated = ReadProject(projectPath, root);
    if (!deleteFromDisk)
    {
      WriteManifest(projectPath, root);
      return updated;
    }

    // Keep the original manifest until the file system accepts the deletion.
    var backup = Path.Combine(directory, $".{Guid.NewGuid():N}.bak");
    WriteManifest(projectPath, root, backup: backup);

    try
    {
      File.Delete(sourcePath);
    }
    catch (Exception deletionError)
    {
      try
      {
        File.Move(backup, projectPath, overwrite: true);
      }
      catch (Exception restoreError)
      {
        throw new IOException($"Could not delete '{sourcePath}' or restore the project. The original project is at '{backup}'.",
          new AggregateException(deletionError, restoreError));
      }

      throw;
    }

    try
    {
      File.Delete(backup);
    }
    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
    {
      System.Diagnostics.Trace.TraceWarning($"Could not remove project backup '{backup}': {ex.Message}");
    }

    return updated;
  }

  /// <summary>Retargets every declaration of a moved source, preserving entry options and binding-specific XML.</summary>
  /// <param name="projectPath">Manifest owning the source.</param>
  /// <param name="oldPath">Previous absolute file path.</param>
  /// <param name="newPath">New absolute file path.</param>
  /// <returns>The updated project with the new source path.</returns>
  internal ZeroProject RetargetFile(string projectPath, string oldPath, string newPath)
  {
    var root = ReadRoot(projectPath, ProjectElement);
    var project = ReadProject(projectPath, root);
    var directory = Path.GetDirectoryName(projectPath)!;
    var relative = RelativePath(projectPath, newPath);
    var found = PathComparer.Equals(project.EntryPath, oldPath);

    if (found)
    {
      var binding = Bindings.Project(Path.GetExtension(projectPath))!;
      var entry = root.Element(binding.EntryElement)!;

      if (entry.Attribute(PathAttribute) is { } attribute)
        attribute.Value = relative;
      else
        entry.Value = relative;
    }
    else if (PathComparer.Equals(project.EntryPath, newPath))
      throw new IOException("The destination is already the project entry.");

    foreach (var file in root.Elements(FileElement))
    {
      var path = ResolvePath(directory, Required(file, PathAttribute));
      if (PathComparer.Equals(path, oldPath))
      {
        file.SetAttributeValue(PathAttribute, relative);
        found = true;
      }
      else if (PathComparer.Equals(path, newPath))
        throw new IOException("The destination is already listed in this project.");
    }

    if (project.Items.Excludes(newPath))
      throw new InvalidDataException("The destination is excluded by a project Remove rule.");

    if (!found)
    {
      if (!project.Items.Includes(oldPath) || !project.Items.Includes(newPath))
        throw new InvalidDataException("The source is no longer part of this project.");

      return project;
    }

    var updated = ReadProject(projectPath, root);
    WriteManifest(projectPath, root);
    return updated;
  }

  /// <summary>Creates a solution from registered projects and loose source files in a folder workspace.</summary>
  /// <param name="folder">The open folder to scan.</param>
  /// <param name="destination">The solution file to write.</param>
  /// <returns>The generated solution workspace.</returns>
  internal ProjectWorkspace SaveFolderAsSolution(string folder, string destination)
  {
    var root = new XElement(SolutionElement);
    List<string> projects = [];
    List<string> sources = [];

    CollectFiles(folder, insideProject: false);
    projects.Sort(PathComparer);
    sources.Sort(PathComparer);

    foreach (var project in projects)
      root.Add(new XElement(ProjectElement, new XAttribute(PathAttribute, RelativePath(destination, project))));

    foreach (var source in sources)
      root.Add(new XElement(FileElement, new XAttribute(PathAttribute, RelativePath(destination, source))));

    var workspace = LoadSolution(destination, root);
    WriteManifest(destination, root);
    return workspace;

    // Include loose files only outside projects to avoid listing their sources twice.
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
          if (Bindings.FileType(file.Extension) != null)
            sources.Add(file.FullName);
        }
      }

      // Skip symbolic links to avoid infinite recursion.
      foreach (var child in new DirectoryInfo(directory).EnumerateDirectories())
      {
        // Skip repository and IDE metadata when discovering projects.
        if (child.Name is not (".git" or ".zeroide" or WorkspaceStateStore.CacheFolder) && (child.Attributes & FileAttributes.ReparsePoint) == 0)
          CollectFiles(child.FullName, insideProject);
      }
    }
  }

  /// <summary>Validates and saves a project manifest.</summary>
  /// <param name="path">The project file to save.</param>
  /// <returns>The saved project's build settings.</returns>
  internal ZeroProject SaveProject(string path)
  {
    var root = ReadRoot(path, ProjectElement);
    var project = ReadProject(path, root);
    WriteManifest(path, root);
    return project;
  }

  /// <summary>Checks the saved baseline and validates the edited draft before replacing the project XML.</summary>
  /// <param name="path">Path to the project manifest.</param>
  /// <param name="baseline">Snapshot from which the properties draft was created.</param>
  /// <param name="draft">Edited project XML to validate and save.</param>
  /// <returns>The project parsed from the saved draft.</returns>
  /// <exception cref="IOException">The project has changed on disk since the baseline was read.</exception>
  internal ZeroProject SaveProperties(string path, XElement baseline, XElement draft)
  {
    var current = ReadProjectRoot(path);
    if (!XNode.DeepEquals(current, baseline))
      throw new IOException("The project changed on disk. Reopen Project Properties before saving.");

    var updated = ReadProject(path, draft);
    current.ReplaceAttributes(draft.Attributes());
    current.ReplaceNodes(draft.Nodes());
    WriteManifest(path, current);
    return updated;
  }

  /// <summary>Saves a solution and rebases its references if the destination directory changes.</summary>
  /// <param name="path">The current solution path.</param>
  /// <param name="destination">The destination path, or the same path to save in place.</param>
  /// <returns>The saved solution workspace.</returns>
  internal ProjectWorkspace SaveSolution(string path, string destination)
  {
    var root = ReadRoot(path, SolutionElement);
    if (!PathComparer.Equals(Path.GetDirectoryName(path), Path.GetDirectoryName(destination)))
    {
      var directory = Path.GetDirectoryName(path)!;
      foreach (var item in SolutionReferences(root))
        item.SetAttributeValue(PathAttribute, RelativePath(destination, ResolvePath(directory, Required(item, PathAttribute))));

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

  /// <summary>Updates the entry while keeping every script in the project.</summary>
  /// <param name="projectPath">Path to the project manifest.</param>
  /// <param name="sourcePath">Local source file selected for the operation.</param>
  /// <returns>The updated project with the new entry path.</returns>
  internal ZeroProject SaveStartupFile(string projectPath, string sourcePath)
  {
    var binding = Bindings.Project(Path.GetExtension(projectPath));
    if (binding is null || !binding.CanSetStartupFile(sourcePath))
      throw new InvalidDataException("Choose a supported startup file for this project.");

    var root = ReadRoot(projectPath, ProjectElement);
    var project = ReadProject(projectPath, root);
    if (PathComparer.Equals(project.EntryPath, sourcePath))
      return project;

    var directory = Path.GetDirectoryName(projectPath)!;
    var listed = new HashSet<string>(PathComparer);

    foreach (var file in root.Elements(FileElement))
      listed.Add(ResolvePath(directory, Required(file, PathAttribute)));

    if (!listed.Contains(sourcePath) && (!project.Items.Includes(sourcePath) || !File.Exists(sourcePath)))
      throw new InvalidDataException("The selected startup file is no longer listed in this project.");

    // Some manifests list the original script only in the entry declaration.
    if (!listed.Contains(project.EntryPath) && (!project.Items.Includes(project.EntryPath) || !File.Exists(project.EntryPath)))
      AppendProjectFile(root, RelativePath(projectPath, project.EntryPath));

    var entry = root.Element(binding.EntryElement)!;
    var relative = RelativePath(projectPath, sourcePath);

    if (entry.Attribute(PathAttribute) is { } attribute)
      attribute.Value = relative;
    else
      entry.Value = relative;

    var updated = ReadProject(projectPath, root);
    WriteManifest(projectPath, root);
    return updated;
  }

  /// <summary>Saves the startup project and returns the resolved build settings.</summary>
  /// <param name="solutionPath">The open solution file.</param>
  /// <param name="projectPath">The absolute path of a project listed in the solution.</param>
  /// <returns>The project selected for F5.</returns>
  internal ZeroProject SaveStartupProject(string solutionPath, string projectPath)
  {
    var root = ReadRoot(solutionPath, SolutionElement);
    var directory = Path.GetDirectoryName(solutionPath)!;

    foreach (var item in SolutionReferences(root))
    {
      if (item.Name != ProjectElement || !PathComparer.Equals(projectPath, ResolvePath(directory, Required(item, PathAttribute))))
        continue;

      var project = ReadProject(projectPath);
      root.SetAttributeValue(StartupProjectAttribute, RelativePath(solutionPath, projectPath));
      WriteManifest(solutionPath, root);
      return project;
    }

    throw new InvalidDataException("The selected startup project is no longer listed in the solution.");
  }

  /// <summary>Rewrites or removes declarations in a directory, including sources in unloaded subfolders.</summary>
  /// <param name="projectPath">Manifest owning the directory.</param>
  /// <param name="oldPath">Original directory path.</param>
  /// <param name="newPath">New directory path, or null for deletion.</param>
  /// <returns>The updated project after rewriting the folder references.</returns>
  internal ZeroProject UpdateFolderReferences(string projectPath, string oldPath, string? newPath)
  {
    var root = ReadRoot(projectPath, ProjectElement);
    var project = ReadProject(projectPath, root);
    var directory = Path.GetDirectoryName(projectPath)!;
    var entry = root.Element(Bindings.Project(Path.GetExtension(projectPath))!.EntryElement);
    var changed = false;
    if (newPath != null && project.Items.Excludes(newPath))
      throw new InvalidDataException("The destination is excluded by a project Remove rule.");

    foreach (var item in new List<XElement>(root.Elements()))
    {
      if (item != entry && item.Name != FileElement && item.Name != FolderElement && item.Name != IncludeDirectoryElement)
        continue;

      var path = item == entry ? project.EntryPath : ResolvePath(directory, Required(item, PathAttribute));
      if (!IsWithinDirectory(oldPath, path))
      {
        if (newPath != null && IsWithinDirectory(newPath, path))
          throw new IOException("The project already references the destination folder.");

        continue;
      }

      if (newPath is null)
      {
        if (item == entry)
          throw new InvalidOperationException("The folder contains the required startup file.");

        item.Remove();
      }
      else
      {
        var relative = RelativePath(projectPath, Path.GetFullPath(Path.GetRelativePath(oldPath, path), newPath));

        if (item.Attribute(PathAttribute) is { } attribute)
          attribute.Value = relative;
        else
          item.Value = relative;
      }

      changed = true;
    }

    if (newPath != null)
      changed |= ProjectItems.RetargetFolder(root, RelativePath(projectPath, oldPath), RelativePath(projectPath, newPath));

    if (!changed)
      return project;

    var updated = ReadProject(projectPath, root);
    WriteManifest(projectPath, root);
    return updated;
  }

  /// <summary>Appends a project item with a <c>Path</c> attribute to the specified XML element.</summary>
  /// <remarks>If the last node is trailing whitespace text, inserts the new element before it and preserves line indentation.</remarks>
  /// <param name="root">The project element receiving the item.</param>
  /// <param name="name">The value to assign to the <c>Path</c> attribute.</param>
  /// <param name="element">The project item type, File or Folder.</param>
  private static void AppendProjectFile(XElement root, string name, string element = FileElement)
  {
    var item = new XElement(element, new XAttribute(PathAttribute, name));
    if (root.LastNode is XText trailing && string.IsNullOrWhiteSpace(trailing.Value))
      trailing.AddBeforeSelf(new XText("\n  "), item);
    else
      root.Add(item);
  }

  /// <summary>Converts a referenced file to a portable path relative to its solution.</summary>
  /// <param name="solutionPath">The solution containing the reference.</param>
  /// <param name="filePath">The absolute path to the referenced file.</param>
  /// <returns>The solution-relative path with forward slashes.</returns>
  private static string RelativePath(string solutionPath, string filePath)
  {
    var relative = Path.GetRelativePath(Path.GetDirectoryName(solutionPath)!, filePath);
    if (Path.IsPathRooted(relative))
      throw new IOException("Select files on the same drive as the project or solution.");

    return relative.Replace(Path.DirectorySeparatorChar, '/');
  }

  /// <summary>Enumerates the file and project references in a solution and its folders.</summary>
  /// <param name="root">The solution or folder element.</param>
  /// <returns>The declarations with solution-relative file paths.</returns>
  private static IEnumerable<XElement> SolutionReferences(XElement root)
  {
    foreach (var item in root.Elements())
    {
      if (item.Name == ProjectElement || item.Name == FileElement)
      {
        yield return item;
      }
      else if (item.Name == FolderElement)
      {
        foreach (var child in SolutionReferences(item))
          yield return child;
      }
    }
  }

  /// <summary>Writes a manifest via a temporary file in its destination directory.</summary>
  /// <param name="path">The manifest path to replace.</param>
  /// <param name="root">The validated XML element to write.</param>
  /// <param name="overwrite">Whether a move may replace an existing destination.</param>
  /// <param name="backup">Optional path for the original manifest when replacing it.</param>
  private static void WriteManifest(string path, XElement root, bool overwrite = true, string? backup = null)
  {
    var temporary = Path.Combine(Path.GetDirectoryName(path)!, $".{Guid.NewGuid():N}.tmp");
    try
    {
      var options = root.Document is null ? SaveOptions.None : SaveOptions.DisableFormatting;
      var document = root.Document ?? new XDocument(root);
      document.Declaration = new XDeclaration("1.0", "utf-8", null);

      if (options == SaveOptions.DisableFormatting &&
          (document.FirstNode is not XText leading || !leading.Value.StartsWith('\n')))
        document.AddFirst(new XText("\n"));

      using (var writer = new StreamWriter(temporary))
        document.Save(writer, options);

      if (backup is null)
        File.Move(temporary, path, overwrite);
      else
        File.Replace(temporary, path, backup);
    }
    finally
    {
      File.Delete(temporary);
    }
  }

  /// <summary>Includes a file implicitly when local and keeps an explicit link for external files.</summary>
  /// <param name="projectPath">Owning project manifest.</param>
  /// <param name="root">XML to edit before saving the batch.</param>
  /// <param name="path">Absolute path of the file being added.</param>
  /// <returns>True when the project XML needs to be saved.</returns>
  private bool IncludeFile(string projectPath, XElement root, string path)
  {
    var relative = RelativePath(projectPath, path);
    var changed = ProjectItems.Restore(root, relative);
    if (new ProjectItems(projectPath, root, IsManifest).Excludes(path))
      throw new InvalidDataException($"Edit the project's Remove pattern before adding '{relative}'.");

    if (IsWithinDirectory(Path.GetDirectoryName(projectPath)!, path))
      return changed;

    AppendProjectFile(root, relative);
    return true;
  }
}
