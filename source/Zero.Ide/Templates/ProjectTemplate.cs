// Copyright Xeno Innovations, Inc. 2026
// See the LICENSE file in the project root for more information.

using System.Collections.Generic;
using System.IO;
using System.Xml.Linq;
using Zero.Ide.Services.Workspace;

namespace Zero.Ide.Templates;

/// <summary>Describes one add-in project choice and its unexpanded output files.</summary>
public sealed class ProjectTemplate
{
  private ProjectTemplate(ProjectWorkspaceLoader workspaces) => Workspaces = workspaces;

  internal ProjectWorkspaceLoader Workspaces { get; }

  public required string Category { get; init; }

  public string? Description { get; init; }

  public required string FileExtension { get; init; }

  public required IReadOnlyList<FileTemplate> Files { get; init; }

  public string? Id { get; init; }

  public string? Language { get; init; }

  public required string Name { get; init; }

  internal XElement Options { get; init; } = new("Options");

  /// <summary>Resolves the project definition and its reusable file templates from the registry.</summary>
  /// <param name="node">The project template declaration.</param>
  /// <param name="templates">File templates indexed by extension ID.</param>
  /// <param name="workspaces">Workspace formats registered alongside this template.</param>
  internal static ProjectTemplate Read(TemplateNode node, IReadOnlyDictionary<string, FileTemplate[]> templates, ProjectWorkspaceLoader workspaces)
  {
    var root = node.Read();
    var config = root.Element("TemplateConfiguration") ?? throw new InvalidDataException("Missing TemplateConfiguration.");
    var projects = new List<XElement>((root.Element("Solution") ?? root.Element("Combine"))?.Elements("Project") ?? []);

    if (projects.Count != 1)
      throw new InvalidDataException("Expected a single project.");

    var project = projects[0];
    var extension = (string?)project.Attribute("type") is { } type
      ? "." + type.TrimStart('.').ToLowerInvariant()
      : workspaces.Bindings.DefaultBinding.ProjectExtension;

    if (workspaces.Bindings.Project(extension) is null)
      throw new InvalidDataException($"Unsupported project type {extension}.");

    List<FileTemplate> files = [];
    foreach (var item in project.Element("Files")?.Elements() ?? [])
    {
      var name = (string?)item.Attribute("name");
      if (item.Name == "File")
        files.Add(new FileTemplate(name ?? throw new InvalidDataException("A file requires a name."), node.Content(item)));
      else if (item.Name == "FileTemplateReference" && (string?)item.Attribute("TemplateID") is { } id)
        foreach (var file in templates[id])
          files.Add(file with { Name = name ?? file.Name });
      else
        throw new InvalidDataException($"Unknown file declaration {item.Name}.");
    }

    if (files.Count == 0 || files.Exists(file => string.IsNullOrWhiteSpace(file.Name)))
      throw new InvalidDataException("Provide at least one named file.");

    return new ProjectTemplate(workspaces)
    {
      Id = node.Id,
      Name = (string?)config.Element("Name") ?? (string?)config.Element("_Name") ?? node.Id,
      Category = (string?)config.Element("Category") ?? "Other",
      Language = (string?)config.Element("LanguageName") ?? (string?)config.Element("Language") ?? "",
      Description = (string?)config.Element("Description") ?? (string?)config.Element("_Description") ?? "",
      FileExtension = extension,
      Options = project.Element("Options") ?? new XElement("Options"),
      Files = files,
    };
  }
}
