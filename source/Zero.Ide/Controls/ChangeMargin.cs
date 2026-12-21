// Copyright Xeno Innovations, Inc. 2026
// See the LICENSE file in the project root for more information.

using System;
using System.ComponentModel;
using System.Diagnostics;
using System.Threading;
using Avalonia;
using Avalonia.Media;
using Avalonia.Threading;
using AvaloniaEdit.Editing;
using Zero.Ide.Extensibility;
using Zero.Ide.ViewModels;

namespace Zero.Ide.Controls;

internal sealed class ChangeMargin : AbstractMargin
{
  private static readonly IBrush SavedBrush = new SolidColorBrush(Color.Parse("#36A052"));
  private static readonly IBrush UnsavedBrush = new SolidColorBrush(Color.Parse("#E6B422"));
  private static readonly IBrush DeletedBrush = new SolidColorBrush(Color.Parse("#DF4B4B"));

  private readonly Lazy<IEditorChangeBaselineProvider?> _provider;
  private readonly DispatcherTimer _editTimer = new() { Interval = TimeSpan.FromMilliseconds(100) };
  private readonly DispatcherTimer _gitTimer = new() { Interval = TimeSpan.FromSeconds(5) };
  private EditorViewModel? _editor;
  private EditorLineChanges _changes = new();
  private string? _gitBaseline;
  private CancellationTokenSource? _request;

  public ChangeMargin(Func<IEditorChangeBaselineProvider?> getProvider)
  {
    ClipToBounds = true;
    _provider = new Lazy<IEditorChangeBaselineProvider?>(getProvider);
    _editTimer.Tick += (_, _) =>
    {
      _editTimer.Stop();
      UpdateMarkers();
    };
    _gitTimer.Tick += (_, _) => RefreshBaselineAsync();
  }

  internal void Connect(EditorViewModel? editor)
  {
    if (ReferenceEquals(_editor, editor))
      return;

    _editor?.PropertyChanged -= OnEditorChanged;
    _editor = editor;
    _editor?.PropertyChanged += OnEditorChanged;
    ResetBaseline();
  }

  private void OnEditorChanged(object? sender, PropertyChangedEventArgs e)
  {
    switch (e.PropertyName)
    {
      case nameof(EditorViewModel.LocalFilePath):
      case nameof(EditorViewModel.Revision):
        ResetBaseline();
        break;
      case nameof(EditorViewModel.SavedText):
        UpdateMarkers();
        RefreshBaselineAsync();
        break;
      case nameof(EditorViewModel.Text):
        _editTimer.Stop();
        _editTimer.Start();
        break;
    }
  }

  private void ResetBaseline()
  {
    _editTimer.Stop();
    _gitTimer.Stop();
    _request?.Cancel();
    _request = null;
    _gitBaseline = null;
    UpdateMarkers();
    if (_editor?.LocalFilePath is not null)
    {
      _gitTimer.Start();
      RefreshBaselineAsync();
    }
  }

  private async void RefreshBaselineAsync()
  {
    if (_request is not null || _editor?.LocalFilePath is not { } path)
      return;

    using var request = new CancellationTokenSource(TimeSpan.FromSeconds(4));
    _request = request;
    try
    {
      if (_provider.Value is not { } provider)
      {
        _gitTimer.Stop();
        return;
      }

      var baseline = await provider.ReadBaselineAsync(path, request.Token);
      if (ReferenceEquals(_request, request) && _gitBaseline != baseline)
      {
        _gitBaseline = baseline;
        UpdateMarkers();
      }
    }
    catch (OperationCanceledException) when (request.IsCancellationRequested)
    {
    }
    catch (Exception ex)
    {
      Trace.TraceWarning($"Could not read the editor change baseline: {ex.Message}");
    }
    finally
    {
      if (ReferenceEquals(_request, request))
        _request = null;
    }
  }

  private void UpdateMarkers()
  {
    _changes = _editor is { } editor
      ? EditorLineChanges.Compare(_gitBaseline ?? editor.OpenedText, editor.SavedText, editor.Text)
      : new EditorLineChanges();
    InvalidateVisual();
  }

  protected override Size MeasureOverride(Size availableSize) => new(8, 0);

  public override void Render(DrawingContext context)
  {
    if (TextView is not { VisualLinesValid: true } view || _editor is null)
      return;

    foreach (var line in view.VisualLines)
    {
      var number = line.FirstDocumentLine.LineNumber;
      var top = line.VisualTop - view.VerticalOffset;
      var brush = _changes.IsUnsaved(number) ? UnsavedBrush : _changes.IsSaved(number) ? SavedBrush : null;
      if (brush is not null)
        context.FillRectangle(brush, new Rect(3, top, 3, line.Height));

      if (_changes.HasDeletionBefore(number))
        DrawDeletion(context, top);

      if (number == _editor.Document.LineCount && _changes.HasDeletionBefore(number + 1))
        DrawDeletion(context, top + line.Height);
    }
  }

  private void DrawDeletion(DrawingContext context, double position)
  {
    if (position < -4 || position > Bounds.Height + 4)
      return;

    var y = Math.Clamp(position, 4, Math.Max(4, Bounds.Height - 4));
    var triangle = new StreamGeometry();
    using (var geometry = triangle.Open())
    {
      geometry.BeginFigure(new Point(1, y - 4), isFilled: true);
      geometry.LineTo(new Point(7, y));
      geometry.LineTo(new Point(1, y + 4));
      geometry.EndFigure(isClosed: true);
    }

    context.DrawGeometry(DeletedBrush, null, triangle);
  }
}
