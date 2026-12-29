// Copyright Xeno Innovations, Inc. 2026
// See the LICENSE file in the project root for more information.

using System.Collections.Generic;

namespace Zero.Ide.Extensibility.Projects;

/// <summary>Contains the relative inputs declared by a project manifest.</summary>
/// <param name="Path">Startup file relative to the manifest.</param>
/// <param name="Point">Optional entry label.</param>
/// <param name="IncludeDirectories">Optional relative include search paths.</param>
public sealed record ProjectEntry(string Path, string? Point = null, IReadOnlyList<string>? IncludeDirectories = null);
