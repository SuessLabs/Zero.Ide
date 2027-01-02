using System.Collections.Generic;
using System.Xml.Linq;
using Zero.Ide.Extensibility.Projects;

namespace StarterAddin;

/// <summary>Describes the example project format and routes builds to its compiler provider.</summary>
public sealed class ExampleProject : IProjectBinding
{
  /// <summary>Gets the provider ID registered by the companion toolchain template.</summary>
  public string CompilerId => "Example.Compiler";

  /// <summary>Gets the XML element name that holds the entry source path.</summary>
  public string EntryElement => "Entry";

  /// <summary>Gets the source file types available for compilation.</summary>
  public IReadOnlyList<ProjectFileType> FileTypes { get; } = [new(".example", true)];

  /// <summary>Gets the project file extension recognized by the IDE.</summary>
  public string ProjectExtension => ".exampleproj";

  /// <summary>Reads the entry source path from the project document.</summary>
  /// <param name="project">The root element of the project file.</param>
  /// <returns>The project entry with an empty path if the entry element is missing.</returns>
  public ProjectEntry ReadEntry(XElement project) =>
    new((string?)project.Element(EntryElement) ?? string.Empty);
}
