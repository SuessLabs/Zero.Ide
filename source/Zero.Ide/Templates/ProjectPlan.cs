// Copyright Xeno Innovations, Inc. 2026
// See the LICENSE file in the project root for more information.

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Xml.Linq;
using Zero.Ide.Addins.ZeroLanguage;
using Zero.Ide.Services.Workspace;

namespace Zero.Ide.Templates;

/// <summary>Holds the exact relative paths and contents used for preview and creation.</summary>
/// <param name="DirectoryPath">New solution directory beneath the chosen location.</param>
/// <param name="SolutionFile">Solution filename within the directory.</param>
/// <param name="Files">Generated text indexed by solution-relative path.</param>
/// <param name="UseGit">Whether to initialize a repository before publishing the directory.</param>
/// <param name="Workspaces">Registered workspace formats used to validate staged output.</param>
internal sealed record ProjectPlan(string DirectoryPath, string SolutionFile, IReadOnlyDictionary<string, string> Files, bool UseGit, ProjectWorkspaceLoader Workspaces)
{
  private const string XmlDeclaration = "<?xml version=\"1.0\" encoding=\"utf-8\"?>";

  /// <summary>Expands a single-project template into a validated solution without writing to disk.</summary>
  /// <param name="template">The selected add-in contribution.</param>
  /// <param name="location">Absolute parent folder selected by the user.</param>
  /// <param name="solution">Solution name without the extension.</param>
  /// <param name="project">Project name without the extension.</param>
  /// <param name="nested">Whether the project has its own subdirectory.</param>
  /// <param name="git">Whether to initialize Git.</param>
  /// <param name="ignore">Whether to generate a Git ignore file.</param>
  internal static ProjectPlan Prepare(ProjectTemplate template, string location, string solution, string project,
    bool nested, bool git = false, bool ignore = true)
  {
    if (!Path.IsPathFullyQualified(location))
      throw new InvalidDataException("Choose an absolute location.");

    TemplatePath.Validate(solution, true);
    TemplatePath.Validate(project, true);

    var destination = Path.Combine(Path.GetFullPath(location), solution);
    var solutionFile = solution + ProjectWorkspaceLoader.SolutionExtension;
    var prefix = nested ? project + "/" : "";
    var projectFile = TemplatePath.Validate(prefix + project + template.FileExtension);
    var files = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
    var root = new XElement("Project", new XAttribute("Version", "1"), template.Options.Elements());

    foreach (var attribute in root.Descendants().Attributes())
    {
      attribute.Value = Expand(attribute.Value);
      if (attribute.Name == "Path")
        attribute.Value = TemplatePath.Validate(attribute.Value);
    }

    var binding = template.Workspaces.Bindings.Project(template.FileExtension)
      ?? throw new InvalidDataException($"Unsupported project type {template.FileExtension}.");
    var entryName = binding.EntryElement;

    var entry = root.Element(entryName);
    if (entry is null)
    {
      entry = new XElement(entryName, new XAttribute("Path", Expand(template.Files[0].Name)));
      root.AddFirst(entry);
    }

    var entryPath = TemplatePath.Validate(binding.ReadEntry(root).Path);
    var hasEntry = false;

    foreach (var file in template.Files)
    {
      var path = TemplatePath.Validate(Expand(file.Name));

      if (!files.TryAdd(prefix + path, file.ExpandContent(path, project, solution)))
        throw new InvalidDataException($"Duplicate template file '{path}'.");

      if (path == entryPath)
        hasEntry = true;
    }

    if (!hasEntry)
      throw new InvalidDataException("The template must generate the startup file.");

    if (!files.TryAdd(projectFile, XmlDeclaration + Environment.NewLine + root))
      throw new InvalidDataException($"Duplicate template file '{projectFile}'.");

    var manifest = new XElement("Solution", new XAttribute("StartupProject", projectFile),
      new XElement("Project", new XAttribute("Path", projectFile)));

    if (!files.TryAdd(solutionFile, XmlDeclaration + Environment.NewLine + manifest))
      throw new InvalidDataException($"Duplicate template file '{solutionFile}'.");

    if (git && ignore)
    {
      files.TryAdd(
        ".gitignore",
        $"{ZeroCompilerProvider.OutputDirectoryName}/\n" +
        $"{ZeroCompilerProvider.ObjectDirectoryName}/\n" +
        $"{WorkspaceStateStore.CacheFolder}/\n");
    }

    return new ProjectPlan(destination, solutionFile, files, git, template.Workspaces);

    string Expand(string value) => value
      .Replace("${Name}", project, StringComparison.Ordinal)
      .Replace("${ProjectName}", project, StringComparison.Ordinal)
      .Replace("${SolutionName}", solution, StringComparison.Ordinal);
  }

  /// <summary>Validates the staged workspace with the IDE loader before moving it into a new directory.</summary>
  /// <returns>The absolute path to the new solution.</returns>
  internal string Create()
  {
    if (Directory.Exists(DirectoryPath) || File.Exists(DirectoryPath))
      throw new IOException("The solution directory already exists. Choose another name or location.");

    var staging = Path.Combine(Path.GetDirectoryName(DirectoryPath)!, $".zero-{Guid.NewGuid():N}");
    Directory.CreateDirectory(staging);
    try
    {
      foreach (var (name, text) in Files)
      {
        var path = Path.Combine(staging, name);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, text);
      }

      Workspaces.Load(Path.Combine(staging, SolutionFile));
      if (UseGit)
      {
        using var git = Process.Start(new ProcessStartInfo("git", "init --quiet")
        {
          WorkingDirectory = staging,
          UseShellExecute = false,
          CreateNoWindow = true,
        }) ?? throw new IOException("Could not start Git.");

        git.WaitForExit();
        if (git.ExitCode != 0)
          throw new IOException("Git could not initialize the repository.");
      }

      Directory.Move(staging, DirectoryPath);
      return Path.Combine(DirectoryPath, SolutionFile);
    }
    finally
    {
      if (Directory.Exists(staging))
        Directory.Delete(staging, recursive: true);
    }
  }
}
