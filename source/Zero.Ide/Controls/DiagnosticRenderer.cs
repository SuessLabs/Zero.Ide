// Copyright Xeno Innovations, Inc. 2026
// See the LICENSE file in the project root for more information.

using System;
using Avalonia;
using Avalonia.Media;
using AvaloniaEdit.Rendering;
using Zero.Ide.Extensibility.Build;
using Zero.Ide.ViewModels.Editor;

namespace Zero.Ide.Controls;

/// <summary>Underlines visible compiler errors from the reported column to the end of the line.</summary>
/// <param name="getModel">Resolves the document currently bound to the recycled view.</param>
internal sealed class DiagnosticRenderer(Func<EditorViewModel?> getModel) : IBackgroundRenderer
{
  private static readonly Pen ErrorPen = new(Brushes.IndianRed, 1.4);

  /// <inheritdoc />
  public KnownLayer Layer => KnownLayer.Background;

  /// <inheritdoc />
  public void Draw(TextView textView, DrawingContext context)
  {
    if (!textView.VisualLinesValid || getModel()?.Diagnostics is not { Count: > 0 } diagnostics)
      return;

    foreach (var item in diagnostics)
    {
      if (item.Severity != DiagnosticSeverity.Error || textView.GetVisualLine(item.Line) is not { } line)
        continue;

      var y = line.VisualTop - textView.VerticalOffset + line.Height - 2;
      var column = Math.Clamp(item.Column - 1, 0, line.FirstDocumentLine.Length);
      var start = line.GetTextLineVisualXPosition(line.TextLines[0], line.GetVisualColumn(column)) - textView.HorizontalOffset;
      var end = Math.Min(textView.Bounds.Width, Math.Max(start + 8, line.TextLines[0].Width - textView.HorizontalOffset));

      for (var x = Math.Max(0, start); x < end; x += 4)
      {
        context.DrawLine(ErrorPen, new Point(x, y), new Point(x + 2, y - 2));
        context.DrawLine(ErrorPen, new Point(x + 2, y - 2), new Point(x + 4, y));
      }
    }
  }
}
