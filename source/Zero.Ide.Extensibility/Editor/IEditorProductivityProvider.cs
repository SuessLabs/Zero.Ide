// Copyright Xeno Innovations, Inc. 2026
// See the LICENSE file in the project root for more information.

using System.Collections.Generic;

namespace Zero.Ide.Extensibility.Editor;

/// <summary>Optional project binding capability for language-specific folding and snippet expansion.</summary>
public interface IEditorProductivityProvider
{
  /// <summary>Finds collapsible spans on a worker thread, leaving each heading visible.</summary>
  /// <param name="path">Name of the source or header file.</param>
  /// <param name="text">Immutable editor snapshot.</param>
  /// <returns>Disjoint or nested spans with zero-based UTF-16 offsets.</returns>
  IEnumerable<FoldRegion> GetFoldRegions(string path, string text);

  /// <summary>Lists reusable templates supported by the active file type.</summary>
  /// <param name="path">Name of the source or header file.</param>
  /// <returns>Available templates in display order.</returns>
  IReadOnlyList<EditorSnippet> GetSnippets(string path);
}

/// <summary>Describes the part of a source construct hidden when it is collapsed.</summary>
/// <param name="Start">Inclusive offset immediately after the visible heading.</param>
/// <param name="End">Exclusive offset at the end of the hidden text.</param>
public readonly record struct FoldRegion(int Start, int End);

/// <summary>Describes a language template that can be inserted as a single undoable edit.</summary>
/// <param name="Shortcut">Short identifier used to select or expand this snippet.</param>
/// <param name="Description">Explanation shown in the snippet picker.</param>
/// <param name="Body">Template using line feeds, tabs for indentation and an optional $end$ caret marker.</param>
public sealed record EditorSnippet(string Shortcut, string Description, string Body);
