// Copyright Xeno Innovations, Inc. 2026
// See the LICENSE file in the project root for more information.

using System;
using System.Collections.Generic;
using System.IO;
using Zero.Ide.Extensibility.Options;

namespace Zero.Ide.Addins.ZeroLanguage.Gui;

/// <summary>Configures the Zero CLI executable used for builds, runs and debugging.</summary>
public sealed class ZeroCompilerOptions : IOptionsPageProvider
{
  internal const string SectionKey = "Compiler";

  /// <inheritdoc />
  public IReadOnlyList<IdeOption> Fields { get; } =
  [
    new IdeOption("Path", "Compiler executable", Hint: "Choose the Zero CLI executable or leave blank to detect the installed compiler.")
    {
      FilePatterns = OperatingSystem.IsWindows() ? ["*.exe"] : ["*"],
      DefaultValue = FindInstalledCompiler(AppContext.BaseDirectory),
    },
  ];

  /// <inheritdoc />
  public string Key => SectionKey;

  /// <inheritdoc />
  public int Order => -10;

  /// <inheritdoc />
  public string ParentCategory => ToolsOptionsCategory.Languages;

  /// <inheritdoc />
  public string Title => "Zero Compiler";

  /// <summary>Finds the Zero CLI installed in the bin directory alongside the IDE directory.</summary>
  /// <param name="ideDirectory">Directory containing the IDE executable.</param>
  public static string FindInstalledCompiler(string ideDirectory)
  {
    var name = OperatingSystem.IsWindows() ? "zero.exe" : "zero";
    var path = Path.GetFullPath(Path.Combine(ideDirectory, "..", "bin", name));
    return File.Exists(path) ? path : string.Empty;
  }

  /// <inheritdoc />
  public string? Validate(IReadOnlyDictionary<string, string> values)
  {
    var path = values.GetValueOrDefault("Path");
    if (string.IsNullOrEmpty(path))
      return null;

    if (path.Contains('\r') || path.Contains('\n'))
      return "The compiler path must be a single line.";

    return Path.IsPathFullyQualified(path) && File.Exists(path)
      ? null
      : "Select an existing compiler executable using its full path, or leave the path blank.";
  }
}
