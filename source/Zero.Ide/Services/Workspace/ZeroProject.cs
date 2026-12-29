// Copyright Xeno Innovations, Inc. 2026
// See the LICENSE file in the project root for more information.

using System.Collections.Generic;
using Zero.Ide.Extensibility.Build;
using Zero.Ide.Extensibility.Formatting;

namespace Zero.Ide.Services.Workspace;

/// <summary>Contains the resolved build inputs for a Zero project.</summary>
/// <param name="Path">The absolute project file path.</param>
/// <param name="EntryPath">The absolute path of the source to compile.</param>
/// <param name="Options">The include directories and entry label.</param>
internal sealed record ZeroProject(string Path, string EntryPath, ProjectBuildOptions Options)
{
  /// <summary>Gets build options keyed by configuration name.</summary>
  public IReadOnlyDictionary<string, ProjectBuildOptions> Configurations { get; init; } = new Dictionary<string, ProjectBuildOptions>();

  /// <summary>Gets optional project-wide formatting preferences.</summary>
  public CodeFormattingOptions? Formatting { get; init; }

  /// <summary>Gets the resolved paths of explicitly declared project folders.</summary>
  public IReadOnlyList<string> Folders { get; init; } = [];

  /// <summary>Gets additional source paths excluding the startup source.</summary>
  public IReadOnlyList<string> Files { get; init; } = [];
}
