// Copyright Xeno Innovations, Inc. 2026
// See the LICENSE file in the project root for more information.

using System;
using System.Collections.Generic;
using System.IO;
using System.Xml.Linq;
using Zero.Ide.Extensibility.Projects;

namespace Zero.Ide.Addins.NsisLanguage;

/// <summary>Registers NSIS scripts and headers, reads the installer startup script and selects the installer runner.</summary>
public sealed partial class NsisProjectBinding : IProjectBinding, ISymbolProvider
{
  /// <summary>Installer language source.</summary>
  public const string Assembler = ".nsl";

  /// <summary>Installer include file.</summary>
  public const string Header = ".nsh";

  /// <summary>Installer script compiled by makensis.</summary>
  public const string Script = ".nsi";

  /// <inheritdoc />
  public string CompilerId => "Zero.Ide.Compiler.Nsis";

  /// <inheritdoc />
  public string EntryElement => "Startup";

  /// <inheritdoc />
  public IReadOnlyList<ProjectFileType> FileTypes { get; } = [new(Script, true), new(Header), new(Assembler)];

  /// <inheritdoc />
  public string OptionsKey => "NSIS";

  /// <inheritdoc />
  public string ProjectExtension => ".nsisproj";

  /// <inheritdoc />
  public bool RunsInstaller => true;

  /// <inheritdoc />
  public bool CanSetStartupFile(string path) => IsScript(path);

  /// <inheritdoc />
  public ProjectEntry ReadEntry(XElement project)
  {
    var startup = new List<XElement>(project.Elements(EntryElement));
    if (startup.Count != 1)
      throw new InvalidDataException("An NSIS project requires exactly one Startup element.");

    var name = ((string?)startup[0].Attribute("Path") ?? startup[0].Value).Trim();
    if (!IsScript(name))
      throw new InvalidDataException($"Startup must point to an {Script} script.");

    return new ProjectEntry(name);
  }

  /// <summary>Checks the suffix of a candidate installer entry.</summary>
  /// <param name="path">The script path or name.</param>
  internal static bool IsScript(string path) => string.Equals(Path.GetExtension(path), Script, StringComparison.OrdinalIgnoreCase);
}
