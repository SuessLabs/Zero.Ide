// Copyright Xeno Innovations, Inc. 2026
// See the LICENSE file in the project root for more information.

using System.Collections.Generic;
using System.Xml.Linq;

namespace Zero.Ide.Extensibility;

/// <summary>Describes a project format and the source files handled by its compiler.</summary>
public interface IProjectBinding
{
  /// <summary>Gets the project suffix, including the leading period.</summary>
  string ProjectExtension { get; }

  /// <summary>Gets the XML element that declares the startup source.</summary>
  string EntryElement { get; }

  /// <summary>Gets the ID of the matching CompilerProvider extension.</summary>
  string CompilerId { get; }

  /// <summary>Gets the source and auxiliary file types recognized by this binding.</summary>
  IReadOnlyList<ProjectFileType> FileTypes { get; }

  /// <summary>Gets whether templates without an explicit type should use this binding.</summary>
  bool IsDefault => false;

  /// <summary>Gets the add-in settings section containing Path, or null to use the default binding.</summary>
  string? OptionsKey => null;

  /// <summary>Gets the compiler location to use when no path has been configured.</summary>
  string DefaultCompilerPath => string.Empty;

  /// <summary>Gets whether the IDE debugger can launch this compiler's output.</summary>
  bool SupportsDebugging => false;

  /// <summary>Gets whether Run should launch an installer from its output directory.</summary>
  bool RunsInstaller => false;

  /// <summary>Whether Solution Explorer can make this project file the startup source.</summary>
  bool CanSetStartupFile(string path) => false;

  /// <summary>Reads the startup declaration and returns project-relative build inputs.</summary>
  /// <param name="project">Validated Project XML root. The host resolves paths and reads shared File elements.</param>
  ProjectEntry ReadEntry(XElement project);
}

/// <summary>Defines a source or auxiliary file type owned by a project binding.</summary>
/// <param name="Extension">Case-insensitive suffix including its leading period.</param>
/// <param name="Buildable">Whether the compiler accepts this file as a build target.</param>
/// <param name="Icon">Optional bundled icon resource name.</param>
public sealed record ProjectFileType(string Extension, bool Buildable = false, string? Icon = null);

/// <summary>Contains the relative inputs declared by a project manifest.</summary>
/// <param name="Path">Startup file relative to the manifest.</param>
/// <param name="Point">Optional entry label.</param>
/// <param name="IncludeDirectories">Optional relative include search paths.</param>
public sealed record ProjectEntry(string Path, string? Point = null, IReadOnlyList<string>? IncludeDirectories = null);
