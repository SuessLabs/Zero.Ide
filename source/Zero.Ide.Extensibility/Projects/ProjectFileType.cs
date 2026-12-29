// Copyright Xeno Innovations, Inc. 2026
// See the LICENSE file in the project root for more information.

namespace Zero.Ide.Extensibility.Projects;

/// <summary>Defines a source or auxiliary file type owned by a project binding.</summary>
/// <param name="Extension">Case-insensitive suffix including its leading period.</param>
/// <param name="Buildable">Whether the compiler accepts this file as a build target.</param>
/// <param name="Icon">Optional bundled icon resource name.</param>
public sealed record ProjectFileType(string Extension, bool Buildable = false, string? Icon = null);
