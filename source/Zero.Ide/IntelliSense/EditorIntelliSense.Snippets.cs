// Copyright 2026-2027 Xeno Innovations, Inc.
// See the LICENSE file in the project root for more information.
// File: EditorIntelliSense.Snippets.cs

using System;
using System.Collections.Generic;
using Avalonia.Media;
using AvaloniaEdit.CodeCompletion;
using AvaloniaEdit.Document;
using AvaloniaEdit.Editing;
using Zero.Ide.Extensibility.Editor;

namespace Zero.Ide.IntelliSense;

/// <summary>Expands language snippets and presents available shortcuts through AvaloniaEdit's completion list.</summary>
internal sealed partial class EditorIntelliSense
{
  /// <summary>Expands a complete shortcut before the caret or offers snippets matching the typed prefix.</summary>
  /// <param name="snippets">Templates contributed by the active language binding.</param>
  internal void ShowSnippets(IReadOnlyList<EditorSnippet> snippets)
  {
    Close();
    if (_editor.IsReadOnly || snippets.Count == 0 || !_editor.TextArea.Selection.IsEmpty)
      return;

    _editor.TextArea.Focus();
    var end = _editor.CaretOffset;
    var start = end;
    while (start > 0 && (char.IsLetterOrDigit(_editor.Document.GetCharAt(start - 1)) || _editor.Document.GetCharAt(start - 1) == '_'))
      start--;

    var prefix = _editor.Document.GetText(start, end - start);
    var matched = false;
    foreach (var snippet in snippets)
    {
      if (snippet.Shortcut.Equals(prefix, StringComparison.OrdinalIgnoreCase))
      {
        Expand(_editor.TextArea, start, end - start, snippet.Body);
        return;
      }

      matched |= snippet.Shortcut.StartsWith(prefix, StringComparison.OrdinalIgnoreCase);
    }

    var window = new CompletionWindow(_editor.TextArea) { StartOffset = matched ? start : end, EndOffset = end };
    foreach (var snippet in snippets)
      window.CompletionList.CompletionData.Add(new SnippetData(snippet));

    window.Closed += (_, _) => _completion = null;
    _completion = window;
    window.Show();
    window.CompletionList.SelectItem(matched ? prefix : "");
  }

  /// <summary>Preserves document indentation and line endings and positions the caret at the template marker.</summary>
  /// <param name="area">Text area receiving the insertion.</param>
  /// <param name="start">First offset of the replaced prefix.</param>
  /// <param name="length">Number of typed characters to replace.</param>
  /// <param name="body">Template provided by the language add-in.</param>
  private static void Expand(TextArea area, int start, int length, string body)
  {
    const string marker = "$end$";
    var document = area.Document;
    var line = document.GetLineByOffset(start);
    var indent = line.Offset;
    while (indent < start && document.GetCharAt(indent) is ' ' or '\t')
      indent++;

    var first = document.GetLineByNumber(1);
    var newline = first.DelimiterLength > 0 ? document.GetText(first.EndOffset, first.DelimiterLength) : Environment.NewLine;
    var text = body.Replace("\t", area.Options.IndentationString)
      .Replace("\n", newline + document.GetText(line.Offset, indent - line.Offset));
    var caret = text.IndexOf(marker, StringComparison.Ordinal);
    if (caret >= 0)
      text = text.Remove(caret, marker.Length);

    document.Replace(start, length, text);
    area.Caret.Offset = start + (caret >= 0 ? caret : text.Length);
    area.Caret.BringCaretToView();
  }

  /// <summary>Adapts one add-in snippet to the completion list.</summary>
  /// <param name="snippet">Shortcut, description and insertion template.</param>
  private sealed class SnippetData(EditorSnippet snippet) : ICompletionData
  {
    public object Content => Text;
    public object Description => snippet.Description;
    public IImage? Image => null;
    public double Priority => 0;
    public string Text => snippet.Shortcut;

    /// <inheritdoc />
    public void Complete(TextArea textArea, ISegment completionSegment, EventArgs insertionRequestEventArgs) =>
      Expand(textArea, completionSegment.Offset, completionSegment.Length, snippet.Body);
  }
}
