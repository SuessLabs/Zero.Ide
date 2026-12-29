// Copyright Xeno Innovations, Inc. 2026
// See the LICENSE file in the project root for more information.

using System.Collections.Generic;
using System.Xml.Linq;

namespace Zero.Ide.Extensibility.Projects;

/// <summary>Describes a project format and the source files handled by its compiler.</summary>
public interface IProjectBinding
{
  /// <summary>Gets the ID of the matching CompilerProvider extension.</summary>
  string CompilerId { get; }

  /// <summary>Gets the compiler location to use when no path has been configured.</summary>
  string DefaultCompilerPath => string.Empty;

  /// <summary>Gets the XML element that declares the startup source.</summary>
  string EntryElement { get; }

  /// <summary>Gets the source and auxiliary file types recognized by this binding.</summary>
  IReadOnlyList<ProjectFileType> FileTypes { get; }

  /// <summary>Gets whether templates without an explicit type should use this binding.</summary>
  bool IsDefault => false;

  /// <summary>Gets the add-in settings section containing Path, or null to use the default binding.</summary>
  string? OptionsKey => null;

  /// <summary>Gets the project suffix, including the leading period.</summary>
  string ProjectExtension { get; }

  /// <summary>Gets whether Run should launch an installer from its output directory.</summary>
  bool RunsInstaller => false;

  /// <summary>Gets whether the IDE debugger can launch this compiler's output.</summary>
  bool SupportsDebugging => false;

  /// <summary>Whether Solution Explorer can make this project file the startup source.</summary>
  /// <param name="path">Candidate source file path.</param>
  /// <returns>True when the file can be selected as the project's startup source.</returns>
  bool CanSetStartupFile(string path) => false;

  /// <summary>Reads the startup declaration and returns project-relative build inputs.</summary>
  /// <param name="project">Validated Project XML root. The host resolves paths and reads shared File elements.</param>
  /// <returns>The startup path, optional entry label, and include paths relative to the manifest.</returns>
  ProjectEntry ReadEntry(XElement project);
}
