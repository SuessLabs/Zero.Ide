// Copyright Xeno Innovations, Inc. 2026
// See the LICENSE file in the project root for more information.

using System.Collections.Generic;

namespace Zero.Ide.Extensibility.Editor;

/// <summary>Contributes line-based completion and hover information for source file types.</summary>
public interface IEditorIntelliSenseProvider
{
  /// <summary>Gets the primary supported file extension, including its leading dot.</summary>
  string FileExtension { get; }

  /// <summary>Gets all supported file extensions, including their leading dots.</summary>
  IReadOnlyList<string> FileExtensions => [FileExtension];

  /// <summary>Gets the suggestions and replacement range at the requested column, or null outside a supported context.</summary>
  /// <param name="query">Current line, cursor position, and available document context.</param>
  /// <returns>Suggestions and their replacement span, or null when no completion applies.</returns>
  EditorCompletionList? GetCompletions(EditorIntelliSenseQuery query);
}
