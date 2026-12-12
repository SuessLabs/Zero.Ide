// Copyright Xeno Innovations, Inc. 2026
// See the LICENSE file in the project root for more information.

using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using AvaloniaEdit;
using AvaloniaEdit.CodeCompletion;
using AvaloniaEdit.Document;
using AvaloniaEdit.Editing;
using AvaloniaEdit.Highlighting;

namespace Zero.Ide.IntelliSense;

internal sealed class ZasmIntelliSense
{
  private readonly TextEditor _editor;
  private readonly Func<bool> _isZasm;
  private CompletionWindow? _completion;

  public ZasmIntelliSense(TextEditor editor, Func<bool> isZasm)
  {
    _editor = editor;
    _isZasm = isZasm;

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

  private void OnKeyDown(object? sender, KeyEventArgs e)
  {
    if (e.Key == Key.Space && e.KeyModifiers == KeyModifiers.Control)
      e.Handled = ShowCompletion();
  }

  private void OnTextEntering(object? sender, TextInputEventArgs e)
  {
    CloseHover();
    if (!IsMnemonicInput(e.Text))
      _completion?.Close();
  }

  private void OnTextEntered(object? sender, TextInputEventArgs e)
  {
    if (IsMnemonicInput(e.Text))
      ShowCompletion(automatic: true);
  }

  private bool ShowCompletion(bool automatic = false)
  {
    if (_editor.IsReadOnly || !_editor.TextArea.Selection.IsEmpty ||
        GetContext(_editor.CaretOffset) is not { } token)
    {
      _completion?.Close();
      return false;
    }

    var prefix = token.Text[..(_editor.CaretOffset - token.Offset)];
    if (automatic && (prefix.Length == 0 || !HasMatch(prefix)))
    {
      _completion?.Close();
      return false;
    }

    if (_completion is not null)
      return true;

    CloseHover();
    var window = new CompletionWindow(_editor.TextArea)
    {
      StartOffset = token.Offset,
      EndOffset = token.EndOffset,
      CloseWhenCaretAtBeginning = automatic,
    };

    foreach (var instruction in ZasmInstructions.All)
      window.CompletionList.CompletionData.Add(new InstructionCompletion(instruction));

    window.Closed += (_, _) => _completion = null;
    _completion = window;
    window.Show();
    window.CompletionList.SelectItem(prefix);
    return true;
  }

  private void OnPointerHover(object? sender, PointerEventArgs e)
  {
    var view = _editor.TextArea.TextView;
    var point = e.GetPosition(view) + view.ScrollOffset;
    if (_completion is not null || !_isZasm() || _editor.Document is not { } document ||
        view.GetPositionFloor(point) is not { } position)
      return;

    var offset = document.GetOffset(position.Location);
    if (GetContext(offset) is not { } token || offset == token.EndOffset)
      return;

    foreach (var instruction in ZasmInstructions.All)
    {
      if (!instruction.Mnemonic.Equals(token.Text, StringComparison.OrdinalIgnoreCase))
        continue;

      ToolTip.SetTip(view, CreateDetails(instruction));
      ToolTip.SetIsOpen(view, true);
      return;
    }
  }

  private void CloseHover()
  {
    var view = _editor.TextArea.TextView;
    if (ToolTip.GetTip(view) is null)
      return;

    ToolTip.SetIsOpen(view, false);
    ToolTip.SetTip(view, null);
  }

  private ZasmInstructionContext? GetContext(int offset)
  {
    if (!_isZasm() || _editor.Document is not { } document ||
        _editor.TextArea.TextView.GetService(typeof(IHighlighter)) is not DocumentHighlighter highlighter)
      return null;

    return ZasmInstructionContext.Find(document, highlighter, offset);
  }

  private static Control CreateDetails(ZasmInstruction instruction)
  {
    var panel = new StackPanel { Spacing = 5, MaxWidth = 360 };
    panel.Children.Add(new TextBlock
    {
      Text = $"{instruction.Mnemonic} · {instruction.Category}",
      FontWeight = FontWeight.SemiBold,
    });
    panel.Children.Add(Wrapped(instruction.Summary));
    panel.Children.Add(Wrapped($"Windows x86  {instruction.WindowsOperands ?? "Unavailable"}"));
    panel.Children.Add(Wrapped($"Linux x64  {instruction.LinuxOperands}"));
    panel.Children.Add(Wrapped(instruction.LinuxExample is { } linuxExample
      ? $"Examples  {instruction.Example} (Windows) · {linuxExample} (Linux)"
      : $"Example  {instruction.Example}"));
    return panel;

    static TextBlock Wrapped(string text) => new() { Text = text, TextWrapping = TextWrapping.Wrap };
  }

  private static bool HasMatch(string prefix)
  {
    foreach (var instruction in ZasmInstructions.All)
      if (instruction.Mnemonic.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
        return true;

    return false;
  }

  private static bool IsMnemonicInput(string? text)
  {
    if (string.IsNullOrEmpty(text))
      return false;

    foreach (var character in text)
      if (!char.IsAsciiLetterOrDigit(character))
        return false;

    return true;
  }

  private sealed class InstructionCompletion(ZasmInstruction instruction) : ICompletionData
  {
    public IImage? Image => null;
    public string Text => instruction.Text;
    public object Content => Text;
    public object Description => CreateDetails(instruction);
    public double Priority => 0;

    public void Complete(TextArea textArea, ISegment completionSegment, EventArgs insertionRequestEventArgs) =>
      textArea.Document.Replace(completionSegment, Text);
  }
}
