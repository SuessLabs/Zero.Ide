// Copyright Xeno Innovations, Inc. 2026
// See the LICENSE file in the project root for more information.

using System;
using System.Collections.Generic;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using AvaloniaEdit;
using AvaloniaEdit.CodeCompletion;
using AvaloniaEdit.Document;
using AvaloniaEdit.Editing;
using AvaloniaEdit.Highlighting;
using Zero.Ide.Extensibility.Editor;

namespace Zero.Ide.IntelliSense;

/// <summary>Manages language completion, hover descriptions and the shared completion popup.</summary>
internal sealed partial class EditorIntelliSense
{
  private readonly TextEditor _editor;
  private readonly Func<string?>? _getDocumentPath;
  private readonly Func<IEditorIntelliSenseProvider?> _getProvider;
  private readonly Func<string?>? _readProjectEntryText;
  private CompletionWindow? _completion;

  public EditorIntelliSense(TextEditor editor, Func<IEditorIntelliSenseProvider?> getProvider,
    Func<string?>? readProjectEntryText = null, Func<string?>? getDocumentPath = null)
  {
    _editor = editor;
    _getProvider = getProvider;
    _readProjectEntryText = readProjectEntryText;
    _getDocumentPath = getDocumentPath;

    var area = editor.TextArea;
    area.AddHandler(InputElement.KeyDownEvent, OnKeyDown, RoutingStrategies.Tunnel);
    area.TextEntering += OnTextEntering;
    area.TextEntered += OnTextEntered;
    area.TextView.PointerHover += OnPointerHover;
    area.TextView.PointerHoverStopped += (_, _) => CloseHover();
    area.TextView.ScrollOffsetChanged += (_, _) => CloseHover();
    editor.DocumentChanged += (_, _) => Close();
  }

  public void Close()
  {
    _completion?.Close();
    CloseHover();
  }

  internal static EditorIntelliSenseQuery ReadQuery(
    TextDocument document, DocumentLine line, DocumentHighlighter? highlighter, int offset)
  {
    var comments = new List<EditorLineSpan>();
    var hasOpenMultilineSpan = false;
    if (highlighter is not null)
    {
      foreach (var section in highlighter.HighlightLine(line.LineNumber).Sections)
        if (section.Color.Name == "Comment")
          comments.Add(new EditorLineSpan(section.Offset - line.Offset, section.Length));

      hasOpenMultilineSpan = !highlighter.GetSpanStack(line.LineNumber).IsEmpty;
    }

    return new EditorIntelliSenseQuery(document.GetText(line), offset - line.Offset, comments, hasOpenMultilineSpan);
  }

  private static Control CreateDetails(EditorCompletionItem item)
  {
    var panel = new StackPanel { Spacing = 5, MaxWidth = 360 };
    panel.Children.Add(new TextBlock
    {
      Text = item.Title,
      FontWeight = FontWeight.SemiBold,
    });

    foreach (var detail in item.Details)
      panel.Children.Add(new TextBlock { Text = detail, TextWrapping = TextWrapping.Wrap });

    return panel;
  }

  private static bool HasMatch(EditorCompletionList list, string prefix)
  {
    foreach (var item in list.Items)
      if (item.Text.StartsWith(prefix, list.TextComparison))
        return true;

    return false;
  }

  private static bool IsIdentifierInput(string? text)
  {
    if (string.IsNullOrEmpty(text))
      return false;

    foreach (var character in text)
      if (!char.IsLetterOrDigit(character) && character != '_')
        return false;

    return true;
  }

  private void CloseHover()
  {
    var view = _editor.TextArea.TextView;
    if (ToolTip.GetTip(view) is null)
      return;

    ToolTip.SetIsOpen(view, false);
    ToolTip.SetTip(view, null);
  }

  private (int Start, EditorCompletionList List)? GetCompletions(int offset, bool isHover = false)
  {
    if (_editor.Document is not { } document || _getProvider() is not { } provider)
      return null;

    var line = document.GetLineByOffset(offset);
    var highlighter = _editor.TextArea.TextView.GetService(typeof(IHighlighter)) as DocumentHighlighter;

    var query = ReadQuery(document, line, highlighter, offset) with
    {
      DocumentText = document.Text,
      DocumentOffset = offset,
      DocumentPath = _getDocumentPath?.Invoke(),
      ReadProjectEntryText = _readProjectEntryText,
      IsHover = isHover,
    };

    if (provider.GetCompletions(query) is not { Items.Count: > 0 } list ||
        list.Range.Start < 0 || list.Range.Start > query.Column || list.Range.Length < 0 ||
        list.Range.Length > line.Length - list.Range.Start || list.Range.End < query.Column)
      return null;

    return (line.Offset + list.Range.Start, list);
  }

  private void OnKeyDown(object? sender, KeyEventArgs e)
  {
    if (e.Key == Key.Space && e.KeyModifiers == KeyModifiers.Control)
      e.Handled = ShowCompletion();
  }

  private void OnPointerHover(object? sender, PointerEventArgs e)
  {
    var view = _editor.TextArea.TextView;
    var point = e.GetPosition(view) + view.ScrollOffset;

    if (_completion is not null || _editor.Document is not { } document ||
        view.GetPositionFloor(point) is not { } position)
      return;

    var offset = document.GetOffset(position.Location);
    if (GetCompletions(offset, isHover: true) is not { } context)
      return;

    var (start, list) = context;
    if (offset == start + list.Range.Length)
      return;

    var token = document.GetText(start, list.Range.Length);
    foreach (var item in list.Items)
    {
      if (!item.Text.Equals(token, list.TextComparison))
        continue;

      ToolTip.SetTip(view, CreateDetails(item));
      ToolTip.SetIsOpen(view, true);
      return;
    }
  }

  private void OnTextEntered(object? sender, TextInputEventArgs e)
  {
    if (!string.IsNullOrEmpty(e.Text))
      ShowCompletion(automatic: true);
  }

  private void OnTextEntering(object? sender, TextInputEventArgs e)
  {
    CloseHover();
    if (!IsIdentifierInput(e.Text))
      _completion?.Close();
  }

  private bool ShowCompletion(bool automatic = false)
  {
    if (_editor.IsReadOnly || !_editor.TextArea.Selection.IsEmpty ||
        GetCompletions(_editor.CaretOffset) is not { } context)
    {
      _completion?.Close();
      return false;
    }

    var (start, list) = context;
    var prefix = _editor.Document.GetText(start, _editor.CaretOffset - start);
    if (automatic && (prefix.Length == 0 ? !list.TriggerOnEmptyPrefix : !HasMatch(list, prefix)))
    {
      _completion?.Close();
      return false;
    }

    if (_completion is not null)
      return true;

    CloseHover();
    var window = new CompletionWindow(_editor.TextArea)
    {
      StartOffset = start,
      EndOffset = start + list.Range.Length,
      CloseWhenCaretAtBeginning = automatic && prefix.Length > 0,
    };

    foreach (var item in list.Items)
      window.CompletionList.CompletionData.Add(new CompletionData(item));

    window.Closed += (_, _) => _completion = null;

    _completion = window;
    window.Show();
    window.CompletionList.SelectItem(prefix);
    return true;
  }

  private sealed class CompletionData(EditorCompletionItem item) : ICompletionData
  {
    public object Content => Text;
    public object Description => CreateDetails(item);
    public IImage? Image => null;
    public double Priority => 0;
    public string Text => item.Text;

    public void Complete(TextArea textArea, ISegment completionSegment, EventArgs insertionRequestEventArgs) =>
      textArea.Document.Replace(completionSegment, Text);
  }
}
