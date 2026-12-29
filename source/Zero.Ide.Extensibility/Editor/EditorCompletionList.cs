// Copyright Xeno Innovations, Inc. 2026
// See the LICENSE file in the project root for more information.

using System;
using System.Collections.Generic;

namespace Zero.Ide.Extensibility.Editor;

/// <summary>A range to replace and the suggestions available at that range.</summary>
/// <param name="Range">Span of the current line to replace when a suggestion is accepted.</param>
/// <param name="Items">Suggestions available at the requested position.</param>
/// <param name="TextComparison">Comparison rule for matching typed text against suggestions.</param>
public sealed record EditorCompletionList(
  EditorLineSpan Range,
  IReadOnlyList<EditorCompletionItem> Items,
  StringComparison TextComparison)
{
  /// <summary>Allows automatic completion when the replacement range has no typed prefix.</summary>
  public bool TriggerOnEmptyPrefix { get; init; }
}
