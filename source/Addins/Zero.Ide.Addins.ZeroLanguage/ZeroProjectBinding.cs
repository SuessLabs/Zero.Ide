// Copyright Xeno Innovations, Inc. 2026
// See the LICENSE file in the project root for more information.

using System;
using System.Collections.Generic;
using System.IO;
using System.Xml.Linq;
using Zero.Ide.Addins.ZeroLanguage.Gui;
using Zero.Ide.Extensibility.Projects;

namespace Zero.Ide.Addins.ZeroLanguage;

/// <summary>Registers Zero source and header types and reads the startup file, entry label and include directories from a project.</summary>
public sealed partial class ZeroProjectBinding : IProjectBinding, ISymbolProvider
{
  /// <summary>Zero assembly source accepted by the CLI.</summary>
  public const string Assembly = ".zasm";

  /// <summary>Shared assembly header.</summary>
  public const string Header = ".zh";

  /// <summary>Zero source recognized by the project model.</summary>
  public const string Source = ".zsrc";

  /// <inheritdoc />
  public string CompilerId => "Zero.Ide.Compiler.Zero";

  /// <inheritdoc />
  public string DefaultCompilerPath => ZeroCompilerOptions.FindInstalledCompiler(AppContext.BaseDirectory);

  /// <inheritdoc />
  public string EntryElement => "Entry";

  /// <inheritdoc />
  public IReadOnlyList<ProjectFileType> FileTypes { get; } =
    [new(Assembly, true, "zero-assembly"), new(Source, Icon: "zero-source"), new(Header)];

  /// <inheritdoc />
  public bool IsDefault => true;

  /// <inheritdoc />
  public string OptionsKey => ZeroCompilerOptions.SectionKey;

  /// <inheritdoc />
  public string ProjectExtension => ".zproj";

  /// <inheritdoc />
  public bool SupportsDebugging => true;

  /// <inheritdoc />
  public ProjectEntry ReadEntry(XElement project)
  {
    using var entries = project.Elements(EntryElement).GetEnumerator();
    if (!entries.MoveNext())
      throw new InvalidDataException("A Zero project must declare one Entry element.");

    var entry = entries.Current;
    if (entries.MoveNext())
      throw new InvalidDataException("A Zero project must declare only one Entry element.");

    var source = RequiredPath(entry);
    if (Path.GetExtension(source).ToLowerInvariant() is not (Assembly or Source))
      throw new InvalidDataException($"Entry Path must refer to a {Assembly} or {Source} file.");

    List<string> includes = [];
    foreach (var include in project.Elements("IncludeDirectory"))
      includes.Add(RequiredPath(include));

    var point = ((string?)entry.Attribute("Point"))?.Trim();
    return new ProjectEntry(source, string.IsNullOrEmpty(point) ? null : point, includes);
  }

  /// <summary>Reads a required, nonempty path.</summary>
  /// <param name="element">The entry or include declaration.</param>
  private static string RequiredPath(XElement element) =>
    ((string?)element.Attribute("Path"))?.Trim() is { Length: > 0 } path
      ? path : throw new InvalidDataException($"{element.Name} requires a Path attribute.");
}
