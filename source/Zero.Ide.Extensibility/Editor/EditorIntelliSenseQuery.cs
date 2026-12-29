// Copyright Xeno Innovations, Inc. 2026
// See the LICENSE file in the project root for more information.

using System;
using System.Collections.Generic;

namespace Zero.Ide.Extensibility.Editor;

/// <summary>The current line, zero-based cursor column, and comment spans reported by the editor's syntax highlighter.</summary>
/// <param name="Line">Current line of source text.</param>
/// <param name="Column">Zero-based column of the completion or hover request.</param>
/// <param name="Comments">Comment spans on the current line.</param>
/// <param name="HasOpenMultilineSpan">True when a multiline syntax span is open at the query position.</param>
public sealed record EditorIntelliSenseQuery(
  string Line,
  int Column,
  IReadOnlyList<EditorLineSpan> Comments,
  bool HasOpenMultilineSpan)
{
  /// <summary>Gets the current, unsaved document text when available.</summary>
  public string? DocumentText { get; init; }

  /// <summary>Gets the zero-based position in DocumentText for completion or hover.</summary>
  public int? DocumentOffset { get; init; }

  /// <summary>Gets the local file path for resolving document-relative references.</summary>
  public string? DocumentPath { get; init; }

  /// <summary>Reads the selected project's entry source when the provider needs project context.</summary>
  public Func<string?>? ReadProjectEntryText { get; init; }

  /// <summary>Indicates that the editor is looking up help for the text under the pointer.</summary>
  public bool IsHover { get; init; }
}
