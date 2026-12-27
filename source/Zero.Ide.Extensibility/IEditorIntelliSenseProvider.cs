// Copyright Xeno Innovations, Inc. 2026
// See the LICENSE file in the project root for more information.

using System;
using System.Collections.Generic;

namespace Zero.Ide.Extensibility;

/// <summary>Contributes line-based completion and hover information for source file types.</summary>
public interface IEditorIntelliSenseProvider
{
  /// <summary>Gets the primary supported file extension, including its leading dot.</summary>
  string FileExtension { get; }

  /// <summary>Gets all supported file extensions, including their leading dots.</summary>
  IReadOnlyList<string> FileExtensions => [FileExtension];

  /// <summary>Gets the suggestions and replacement range at the requested column, or null outside a supported context.</summary>
  EditorCompletionList? GetCompletions(EditorIntelliSenseQuery query);
}

/// <summary>A zero-based range in a single document line.</summary>
public readonly record struct EditorLineSpan(int Start, int Length)
{
  public int End => Start + Length;
}

/// <summary>The current line, zero-based cursor column, and comment spans reported by the editor's syntax highlighter.</summary>
public sealed record EditorIntelliSenseQuery(
  string Line, int Column, IReadOnlyList<EditorLineSpan> Comments, bool HasOpenMultilineSpan)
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

/// <summary>A range to replace and the suggestions available at that range.</summary>
public sealed record EditorCompletionList(
  EditorLineSpan Range, IReadOnlyList<EditorCompletionItem> Items, StringComparison TextComparison)
{
  /// <summary>Allows automatic completion when the replacement range has no typed prefix.</summary>
  public bool TriggerOnEmptyPrefix { get; init; }
}

/// <summary>Text to insert and the heading and paragraphs shown in completion and hover help.</summary>
public sealed record EditorCompletionItem(string Text, string Title, IReadOnlyList<string> Details);
