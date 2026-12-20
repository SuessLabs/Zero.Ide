// Copyright Xeno Innovations, Inc. 2026
// See the LICENSE file in the project root for more information.

using System.Collections.Generic;
using System.IO;

namespace Zero.Ide.Templates;

/// <summary>Describes a reusable text file contributed through the FileTemplates extension point.</summary>
/// <param name="Name">Default output filename, including template variables.</param>
/// <param name="Content">Unexpanded text from the template or its source file.</param>
public sealed record FileTemplate(string Name, string Content)
{
  /// <summary>Loads the files defined by a MonoDevelop-style file template.</summary>
  /// <param name="node">The add-in declaration providing the XML definition.</param>
  internal static FileTemplate[] Read(TemplateNode node)
  {
    List<FileTemplate> files = [];
    foreach (var file in node.Read().Element("TemplateFiles")?.Elements("File") ?? [])
      files.Add(new FileTemplate((string?)file.Attribute("name") ?? "", node.Content(file)));

    return files.Count > 0 ? [.. files] : throw new InvalidDataException("Missing TemplateFiles/File.");
  }
}
