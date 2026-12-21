// Copyright Xeno Innovations, Inc. 2026
// See the LICENSE file in the project root for more information.

using System;
using System.ComponentModel;
using System.Diagnostics;
using System.Threading;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using AvaloniaEdit.Editing;
using Zero.Ide.Extensibility;
using Zero.Ide.ViewModels;

namespace Zero.Ide.Controls;

internal sealed class ChangeMargin : AbstractMargin
{
  private static readonly IBrush DeletedBrush = new SolidColorBrush(Color.Parse("#DF4B4B"));
  private static readonly IBrush SavedBrush = new SolidColorBrush(Color.Parse("#36A052"));
  private static readonly IBrush UnsavedBrush = new SolidColorBrush(Color.Parse("#E6B422"));

  private readonly DispatcherTimer _editTimer = new() { Interval = TimeSpan.FromMilliseconds(100) };
  private readonly DispatcherTimer _gitTimer = new() { Interval = TimeSpan.FromSeconds(5) };
  private readonly Lazy<IEditorChangeBaselineProvider?> _provider;

  private EditorLineChanges _changes = new();
  private EditorViewModel? _editor;
  private string? _gitBaseline;
  private CancellationTokenSource? _request;

  public ChangeMargin(Func<IEditorChangeBaselineProvider?> getProvider)
  {
    ClipToBounds = true;
    IsVisible = false;
    Cursor = new Cursor(StandardCursorType.Hand);
    _provider = new Lazy<IEditorChangeBaselineProvider?>(getProvider);

    _editTimer.Tick += (_, _) =>
    {
      _editTimer.Stop();
      UpdateMarkers();
    };

    _gitTimer.Tick += (_, _) => RefreshBaselineAsync();
  }

  public override void Render(DrawingContext context)
  {
    context.FillRectangle(Brushes.Transparent, new Rect(Bounds.Size));
    if (TextView is not { VisualLinesValid: true } view || _editor is null)
      return;

    foreach (var line in view.VisualLines)
    {
      var number = line.FirstDocumentLine.LineNumber;
      var top = line.VisualTop - view.VerticalOffset;
      var brush = _changes.IsUnsaved(number)
        ? UnsavedBrush
        : _changes.IsSaved(number)
          ? SavedBrush
          : null;

      if (brush is not null)
        context.FillRectangle(brush, new Rect(3, top, 3, line.Height));

      if (_changes.HasDeletionBefore(number))
        DrawDeletion(context, top);

      if (number == _editor.Document.LineCount && _changes.HasDeletionBefore(number + 1))
        DrawDeletion(context, top + line.Height);
    }
  }

  internal void Connect(EditorViewModel? editor)
  {
    if (ReferenceEquals(_editor, editor))
      return;

    _editor?.PropertyChanged -= OnEditorChanged;
    _editor = editor;
    _editor?.PropertyChanged += OnEditorChanged;

    IsVisible = ReadTrackingEnabled();
    ResetBaseline();
  }

  protected override Size MeasureOverride(Size availableSize) => new(8, 0);

  protected override void OnPointerPressed(PointerPressedEventArgs e)
  {
    base.OnPointerPressed(e);
    if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed || _editor is not { } editor ||
        TextView is not { VisualLinesValid: true } view)
      return;

    if (_editTimer.IsEnabled)
    {
      _editTimer.Stop();
      UpdateMarkers();
    }

    var y = e.GetPosition(this).Y;
    EditorChange? change = null;

    foreach (var line in view.VisualLines)
    {
      var number = line.FirstDocumentLine.LineNumber;
      var top = line.VisualTop - view.VerticalOffset;
      if (HitsDeletion(y, top))
        change = _changes.GetChange(number, deletion: true);

      if (number == editor.Document.LineCount && HitsDeletion(y, top + line.Height))
        change ??= _changes.GetChange(number + 1, deletion: true);

      if (change is not null)
        break;
    }

    if (change is null && view.GetVisualLineFromVisualTop(y + view.VerticalOffset) is { } active)
      change = _changes.GetChange(active.FirstDocumentLine.LineNumber, deletion: false);

    if (change is null)
      return;

    ShowDiff(editor, change);
    e.Handled = true;
  }

  private static Control CreatePreview(string label, string text, IBrush brush, FontFamily font)
  {
    var panel = new StackPanel { Spacing = 4 };
    panel.Children.Add(new TextBlock { Text = label, FontWeight = FontWeight.SemiBold });
    panel.Children.Add(new Border
    {
      BorderBrush = brush,
      BorderThickness = new Thickness(3, 0, 0, 0),
      Padding = new Thickness(8, 2),
      Child = new SelectableTextBlock
      {
        Text = text.Length == 0 ? "(no lines)" : text,
        FontFamily = font,
      },
    });

    return panel;
  }

  private void CloseDiff()
  {
    if (FlyoutBase.GetAttachedFlyout(this) is { } flyout)
    {
      FlyoutBase.SetAttachedFlyout(this, null);
      flyout.Hide();
    }
  }

  private double DeletionCenter(double position) => Math.Clamp(position, 4, Math.Max(4, Bounds.Height - 4));

  private void DrawDeletion(DrawingContext context, double position)
  {
    if (position < -4 || position > Bounds.Height + 4)
      return;

    var y = DeletionCenter(position);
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

  private bool HitsDeletion(double pointer, double position) =>
    position >= -4 && position <= Bounds.Height + 4 && Math.Abs(pointer - DeletionCenter(position)) <= 4;

  private void OnEditorChanged(object? sender, PropertyChangedEventArgs e)
  {
    if (e.PropertyName == nameof(EditorViewModel.Settings))
    {
      var enabled = ReadTrackingEnabled();
      if (enabled != IsVisible)
      {
        IsVisible = enabled;
        ResetBaseline();
      }

      return;
    }

    if (!IsVisible)
      return;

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

      case nameof(EditorViewModel.IsDebugReadOnly):
        CloseDiff();
        break;

      case nameof(EditorViewModel.Text):
        CloseDiff();
        _editTimer.Stop();
        _editTimer.Start();
        break;
    }
  }

  private bool ReadTrackingEnabled()
  {
    if (_editor is null)
      return false;

    try
    {
      return _editor.SettingsService is not { } settings || _provider.Value is not { OptionsKey: { } key } provider ||
        provider.IsTrackingEnabled(settings.ReadAddinOptions(key));
    }
    catch (Exception ex)
    {
      Trace.TraceWarning($"Could not read editor change tracking options: {ex.Message}");
      return true;
    }
  }

  private async void RefreshBaselineAsync()
  {
    if (!IsVisible || _request is not null || _editor?.LocalFilePath is not { } path)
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

  private void ResetBaseline()
  {
    _editTimer.Stop();
    _gitTimer.Stop();
    _request?.Cancel();
    _request = null;
    _gitBaseline = null;

    UpdateMarkers();

    if (IsVisible && _editor?.LocalFilePath is not null)
    {
      _gitTimer.Start();
      RefreshBaselineAsync();
    }
  }

  private void ShowDiff(EditorViewModel editor, EditorChange change)
  {
    CloseDiff();
    var document = editor.Document;
    var snapshot = document.Text;
    var revert = new Button
    {
      Content = "Revert Change",
      HorizontalAlignment = HorizontalAlignment.Left,
      IsEnabled = !editor.IsDebugReadOnly,
    };
    revert.Click += (_, _) =>
    {
      CloseDiff();

      if (!ReferenceEquals(_editor, editor) ||
          !ReferenceEquals(editor.Document, document) ||
          editor.IsDebugReadOnly ||
          document.Text != snapshot)
        return;

      document.Replace(change.Offset, change.Length, change.Replacement);
      TextArea?.Focus();
    };

    var font = new FontFamily(editor.Settings.FontFamily);
    var diff = new StackPanel { Spacing = 8 };
    var before = change.IsUnsaved
      ? "Last saved"
      : _gitBaseline is null ? "When opened" : "Git HEAD";

    diff.Children.Add(CreatePreview(before, change.Before, DeletedBrush, font));
    diff.Children.Add(CreatePreview("Current", change.After, SavedBrush, font));

    var content = new StackPanel { Spacing = 10, MinWidth = 270, MaxWidth = 620 };
    content.Children.Add(new ScrollViewer
    {
      Content = diff,
      MaxHeight = 300,
      HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
    });

    content.Children.Add(revert);

    var flyout = new Flyout { Content = content, Placement = PlacementMode.Right };
    flyout.Closed += (_, _) =>
    {
      if (ReferenceEquals(FlyoutBase.GetAttachedFlyout(this), flyout))
        FlyoutBase.SetAttachedFlyout(this, null);
    };

    FlyoutBase.SetAttachedFlyout(this, flyout);
    flyout.ShowAt(this, showAtPointer: true);
  }

  private void UpdateMarkers()
  {
    CloseDiff();
    _changes = IsVisible && _editor is { } editor
      ? EditorLineChanges.Compare(_gitBaseline ?? editor.OpenedText, editor.SavedText, editor.Text)
      : new EditorLineChanges();

    InvalidateVisual();
  }
}
