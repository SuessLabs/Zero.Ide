// Copyright Xeno Innovations, Inc. 2026
// See the LICENSE file in the project root for more information.

using System.Collections.Generic;

namespace Zero.Ide.Extensibility.Build;

/// <summary>Contains build options from a Zero project file.</summary>
/// <param name="IncludeDirectories">Absolute include directories in search order.</param>
/// <param name="EntryPoint">The optional assembly label to execute when the program starts.</param>
public sealed record ProjectBuildOptions(IReadOnlyList<string> IncludeDirectories, string? EntryPoint)
{
  /// <summary>Gets the selected configuration's XML attributes other than its name.</summary>
  public IReadOnlyDictionary<string, string> Properties { get; init; } = new Dictionary<string, string>();

  /// <summary>Gets whether to produce debug information, or null for the compiler's default.</summary>
  public bool? DebugSymbols { get; init; }

  /// <summary>Gets the resolved launch directory, or null for the default location.</summary>
  public string? WorkingDirectory { get; init; }

  /// <summary>Gets the command-line arguments for Run Without Debugging.</summary>
  public string Arguments { get; init; } = "";

  /// <summary>Gets the environment overrides for launching the built program.</summary>
  public IReadOnlyDictionary<string, string> EnvironmentVariables { get; init; } = new Dictionary<string, string>();
}
