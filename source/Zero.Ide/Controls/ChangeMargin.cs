// Copyright Xeno Innovations, Inc. 2026
// See the LICENSE file in the project root for more information.

using System;
using System.ComponentModel;
using System.Diagnostics;
using System.Threading;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using AvaloniaEdit.Editing;
using Zero.Ide.Core.Text;
using Zero.Ide.Extensibility.Editor;
using Zero.Ide.ViewModels.Editor;

namespace Zero.Ide.Controls;

/// <summary>
///   Displays line-level change indicators in the editor margin, compares current content with saved and baseline text,
///   and provides diff, revert, and Git stage or unstage actions for selected changes.
/// </summary>
/// <remarks>
///   Uses the opened snapshot or a Git baseline to compute markers for unsaved, saved, and deleted lines.
///   Updates are driven by editor and repository notifications, and visibility follows the configured
///   change-tracking option.
/// </remarks>
internal sealed class ChangeMargin : AbstractMargin
{
  /// <summary>Timeout duration, in seconds, for Git actions.</summary>
  private const int GitActionTimeoutSeconds = 15;

  private static readonly IBrush DeletedBrush = new SolidColorBrush(Color.Parse("#DF4B4B"));
  private static readonly IBrush SavedBrush = new SolidColorBrush(Color.Parse("#36A052"));
  private static readonly IBrush UnsavedBrush = new SolidColorBrush(Color.Parse("#E6B422"));

  private readonly DispatcherTimer _editTimer = new() { Interval = TimeSpan.FromMilliseconds(100) };
  private readonly Lazy<IEditorChangeBaselineProvider?> _provider;

  private IDisposable? _baselineWatch;
  private EditorLineChanges _changes = new();
  private EditorViewModel? _editor;
  private string? _gitBaseline;
  private bool _refreshPending;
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

  /// <summary>
  ///   Adds Stage Change and Unstage Change actions to the flyout UI and
  ///   connects them to Git index operations for the selected change.
  /// </summary>
  /// <remarks>
  ///   If no saved range is available, staging is not offered. Git operations are executed with a timeout,
  ///   action buttons are disabled while requests run, and status text is updated for success, unavailable
  ///   hunks, and errors.
  /// </remarks>
  /// <param name="content">The container that receives the stage/unstage controls and status text.</param>
  /// <param name="flyout">The flyout that hosts the controls and provides the closed lifecycle signal.</param>
  /// <param name="provider">Provides stage and unstage operations for the current change against Git.</param>
  /// <param name="editor">Supplies the saved editor text used to compute applicable Git hunk actions.</param>
  /// <param name="change">Identifies the change and saved range to stage or unstage.</param>
  /// <param name="path">The repository-relative file path for the change.</param>
  /// <param name="baseline">The baseline text used to compute Git staging operations.</param>
  private static void AddStageActions(
    StackPanel content,
    Flyout flyout,
    IEditorChangeStageProvider provider,
    EditorViewModel editor,
    EditorChange change,
    string path,
    string baseline)
  {
    var stage = new Button { Content = "Stage Change", IsEnabled = false };
    var unstage = new Button { Content = "Unstage Change", IsEnabled = false };
    content.Children.Add(new WrapPanel { ItemSpacing = 8, LineSpacing = 4, Children = { stage, unstage } });

    var status = new TextBlock { TextWrapping = TextWrapping.Wrap };
    content.Children.Add(status);

    if (change.SavedRange is not { } range)
    {
      status.Text = "Save this change to update the Git index.";
      return;
    }

    var saved = editor.SavedText;
    var closed = false;
    EditorChangeStageActions? actions = null;

    flyout.Closed += (_, _) => closed = true;
    stage.Click += async (_, _) => await ApplyAsync(actions?.Stage, "Change staged.");
    unstage.Click += async (_, _) => await ApplyAsync(actions?.Unstage, "Change unstaged.");

    _ = LoadAsync();

    async Task LoadAsync(string? notice = null)
    {
      stage.IsEnabled = unstage.IsEnabled = false;
      status.Text = notice ?? "Reading Git changes…";

      // Use a separate cancellation token source for the Git operation
      // so that we can timeout if it takes too long.
      using var request = new CancellationTokenSource(TimeSpan.FromSeconds(GitActionTimeoutSeconds));

      try
      {
        actions = await provider.GetStageActionsAsync(path, baseline, saved, range, request.Token);
        if (closed)
          return;

        stage.IsEnabled = actions?.Stage is not null;
        unstage.IsEnabled = actions?.Unstage is not null;
        status.Text = notice ?? (stage.IsEnabled || unstage.IsEnabled ? string.Empty : "No Git hunk fits this change.");
        status.IsVisible = status.Text.Length > 0;
      }
      catch (Exception ex)
      {
        if (!closed)
          ShowError(ex, request.IsCancellationRequested);
      }
    }

    async Task ApplyAsync(Func<CancellationToken, Task>? apply, string notice)
    {
      if (closed || apply is null)
        return;

      stage.IsEnabled = unstage.IsEnabled = false;
      status.IsVisible = true;
      status.Text = "Updating the Git index…";
      using var request = new CancellationTokenSource(TimeSpan.FromSeconds(GitActionTimeoutSeconds));

      try
      {
        await apply(request.Token);
        if (!closed)
          await LoadAsync(notice);
      }
      catch (Exception ex)
      {
        if (!closed)
          ShowError(ex, request.IsCancellationRequested);
      }
    }

    void ShowError(Exception error, bool timedOut)
    {
      status.IsVisible = true;
      status.Text = timedOut ? "Git did not respond in time." : error.Message;
    }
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

  /// <summary>Draws a filled triangular deletion marker at the specified vertical position when it is within the drawable bounds.</summary>
  /// <remarks>Skips rendering when the position is outside the visible range extended by the marker size.</remarks>
  /// <param name="context">Drawing context used to render the marker geometry.</param>
  /// <param name="position">Vertical position, in control coordinates, used to place the marker.</param>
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
    if (!IsVisible || _editor?.LocalFilePath is not { } path)
      return;

    if (_request is not null)
    {
      _refreshPending = true;
      return;
    }

    using var request = new CancellationTokenSource(TimeSpan.FromSeconds(4));
    _request = request;

    try
    {
      if (_provider.Value is not { } provider)
        return;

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
      {
        _request = null;

        if (_refreshPending)
        {
          _refreshPending = false;
          RefreshBaselineAsync();
        }
      }
    }
  }

  private void ResetBaseline()
  {
    _editTimer.Stop();
    _baselineWatch?.Dispose();
    _baselineWatch = null;
    _refreshPending = false;
    _request?.Cancel();
    _request = null;
    _gitBaseline = null;

    UpdateMarkers();

    if (IsVisible && _editor?.LocalFilePath is { } path)
    {
      try
      {
        _baselineWatch = _provider.Value?.WatchBaseline(path, RefreshBaselineAsync);
      }
      catch (Exception ex)
      {
        Trace.TraceWarning($"Could not watch the editor change baseline: {ex.Message}");
      }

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

    if (_gitBaseline is { } baseline && editor.LocalFilePath is { } path && _provider.Value is IEditorChangeStageProvider staging)
      AddStageActions(content, flyout, staging, editor, change, path, baseline);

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
