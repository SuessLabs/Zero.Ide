// Copyright 2026-2027 Xeno Innovations, Inc.
// See the LICENSE file in the project root for more information.
// File: EditorView.axaml.cs

using System.ComponentModel;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Markup.Xaml.MarkupExtensions;
using Avalonia.Media;
using Avalonia.VisualTree;
using AvaloniaEdit;
using Zero.Ide.Adapters;
using Zero.Ide.Addins;
using Zero.Ide.Controls;
using Zero.Ide.Core.Models;
using Zero.Ide.Highlighting;
using Zero.Ide.IntelliSense;
using Zero.Ide.Themes;
using Zero.Ide.ViewModels.Editor;

namespace Zero.Ide.Views.Editor;

/// <summary>Connects AvaloniaEdit to document state, margins and IntelliSense.</summary>
public partial class EditorView : UserControl
{
  private readonly AddinHost? _addins;
  private readonly ChangeMargin _changeMargin;
  private readonly DebugMargin _debugMargin;
  private readonly EditorIntelliSense _intelliSense;

  private AvaloniaEditActions? _editorActions;
  private bool _restoringPosition;
  private EditorViewModel? _viewModel;

  /// <summary>Creates an editor without an add-in host.</summary>
  public EditorView() : this(null)
  {
  }

  /// <summary>Initializes editor margins, language services and event handlers.</summary>
  /// <param name="addins">The optional host supplying editor integrations.</param>
  internal EditorView(AddinHost? addins)
  {
    InitializeComponent();
    _addins = addins;

    _debugMargin = new DebugMargin(() => _viewModel);
    _debugMargin.Bind(DebugMargin.GutterBrushProperty, new DynamicResourceExtension("IdeGutterBrush"));
    _debugMargin.Cursor = new Cursor(StandardCursorType.Hand);

    _changeMargin = new ChangeMargin(() => _addins?.GetEditorChangeBaselineProvider());

    ToolTip.SetTip(_debugMargin, "Click to toggle a breakpoint");

    Editor.TextArea.LeftMargins.Insert(0, _debugMargin);
    Editor.TextArea.LeftMargins.Insert(1, _changeMargin);
    Editor.TextArea.TextView.VisualLinesChanged += (_, _) => _changeMargin.InvalidateVisual();
    Editor.TextArea.TextView.BackgroundRenderers.Add(new ExecutionLineRenderer(() => _viewModel));
    Editor.TextArea.TextView.BackgroundRenderers.Add(new DiagnosticRenderer(() => _viewModel));
    Editor.TextArea.Caret.PositionChanged += (_, _) =>
    {
      if (!_restoringPosition && _viewModel is { } model && Editor.Document == model.Document)
      {
        model.CaretLine = Editor.TextArea.Caret.Line;
        model.CaretColumn = Editor.TextArea.Caret.Column;
      }
    };
    Editor.TextArea.TextView.ScrollOffsetChanged += (_, _) =>
    {
      if (!_restoringPosition && _viewModel is { } model && Editor.Document == model.Document)
      {
        model.HorizontalOffset = Editor.TextArea.TextView.HorizontalOffset;
        model.VerticalOffset = Editor.TextArea.TextView.VerticalOffset;
      }
    };

    Editor.Options.CutCopyWholeLine = false;
    Editor.Options.HighlightCurrentLine = true;
    _intelliSense = new EditorIntelliSense(Editor, () =>
      _viewModel?.FileName is { Length: > 0 } fileName
        ? _addins?.GetEditorIntelliSenseProviderForFile(fileName)
        : null, () => _viewModel?.ReadProjectEntryText?.Invoke(), () => _viewModel?.LocalFilePath);

    ActualThemeVariantChanged += (_, _) => UpdateHighlighting();
    DataContextChanged += (_, _) => ConnectViewModel();

    ConnectViewModel();
  }

  /// <summary>Gets the underlying AvaloniaEdit control.</summary>
  public TextEditor Editor => SourceEditor;

  /// <summary>Connects editor actions when the view enters the visual tree.</summary>
  /// <param name="e">The visual tree attachment event data.</param>
  protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
  {
    base.OnAttachedToVisualTree(e);
    _editorActions = new AvaloniaEditActions(Editor);
    ConnectViewModel();
  }

  /// <summary>Closes completion UI and disconnects document handlers and editor actions.</summary>
  /// <param name="e">The visual tree attachment event data.</param>
  protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
  {
    _intelliSense.Close();
    DisconnectProductivity();
    _changeMargin.Connect(null);
    _viewModel?.PropertyChanged -= OnDocumentChanged;

    if (_editorActions is not null)
    {
      _viewModel?.DetachEditorActions(_editorActions);
      _editorActions.Dispose();
    }

    _viewModel = null;
    _editorActions = null;

    base.OnDetachedFromVisualTree(e);
  }

  /// <summary>Applies editing and display preferences to the text control.</summary>
  private void ApplySettings()
  {
    var settings = _viewModel?.Settings ?? IdeSettings.Default;

    Editor.FontFamily = new FontFamily(settings.FontFamily);
    Editor.FontSize = settings.FontSize;
    Editor.ShowLineNumbers = settings.ShowLineNumbers;
    Editor.WordWrap = settings.WordWrap;
    Editor.Options.IndentationSize = settings.IndentationSize;
    Editor.Options.ConvertTabsToSpaces = settings.ConvertTabsToSpaces;
    Editor.Options.ShowColumnRulers = _viewModel?.ProjectFormatting != null;
    Editor.Options.ColumnRulerPositions = [_viewModel?.ProjectFormatting?.ColumnWidth ?? 100];
  }

  /// <summary>Reconnects the view to the current editor data context.</summary>
  private void ConnectViewModel()
  {
    DisconnectProductivity();
    if (!ReferenceEquals(_viewModel, DataContext))
      _intelliSense.Close();

    _viewModel?.PropertyChanged -= OnDocumentChanged;
    if (_editorActions is not null)
      _viewModel?.DetachEditorActions(_editorActions);

    _viewModel = DataContext as EditorViewModel;
    _viewModel?.PropertyChanged += OnDocumentChanged;

    if (_editorActions is not null)
      _viewModel?.AttachEditorActions(_editorActions);

    if (_editorActions is not null)
      _changeMargin.Connect(_viewModel);

    ApplySettings();
    ConnectProductivity();
    UpdateHighlighting();
    RestorePosition();
    RevealLocation();
  }

  /// <summary>Refreshes the editor when bound document state changes.</summary>
  /// <param name="sender">The event source.</param>
  /// <param name="e">The property changed event data.</param>
  private void OnDocumentChanged(object? sender, PropertyChangedEventArgs e)
  {
    if (e.PropertyName == nameof(EditorViewModel.Position))
      RestorePosition();

    if (e.PropertyName == nameof(EditorViewModel.PendingLocation))
      RevealLocation();

    if (e.PropertyName == nameof(EditorViewModel.Diagnostics))
      Editor.TextArea.TextView.InvalidateLayer(AvaloniaEdit.Rendering.KnownLayer.Background);

    if (e.PropertyName == nameof(EditorViewModel.Bookmarks))
      _debugMargin.InvalidateVisual();

    if (e.PropertyName is nameof(EditorViewModel.Breakpoints) or nameof(EditorViewModel.ExecutionLine))
    {
      _debugMargin.InvalidateVisual();
      Editor.TextArea.TextView.InvalidateLayer(AvaloniaEdit.Rendering.KnownLayer.Background);

      if (e.PropertyName == nameof(EditorViewModel.ExecutionLine) &&
          _viewModel?.ExecutionLine is > 0 and var line &&
          line <= Editor.Document.LineCount)
      {
        Editor.CaretOffset = Editor.Document.GetLineByNumber(line).Offset;
        Editor.ScrollToLine(line);

        if (TopLevel.GetTopLevel(this) is Window window)
          window.Activate();

        Editor.TextArea.Focus();
      }
    }

    if (e.PropertyName == nameof(EditorViewModel.Settings))
      ApplySettings();

    if (e.PropertyName is nameof(EditorViewModel.FileName) or nameof(EditorViewModel.IsDebugReadOnly))
      _intelliSense.Close();

    if (e.PropertyName is nameof(EditorViewModel.Document) or nameof(EditorViewModel.FileName))
      ConnectProductivity();

    if (e.PropertyName == nameof(EditorViewModel.FileName))
      UpdateHighlighting();

    if (e.PropertyName != nameof(EditorViewModel.Revision))
      return;

    Editor.CaretOffset = 0;
    Editor.ScrollTo(1, 1, AvaloniaEdit.Rendering.VisualYPosition.LineTop, 0, 0);
    Editor.TextArea.Focus();
  }

  /// <summary>Restores the bound tab after layout has measured the scrollable extent.</summary>
  private void RestorePosition()
  {
    if (_editorActions == null || _viewModel is not { } model || model.PendingLocation != null)
      return;

    var position = model.Position;
    _restoringPosition = true;
    Avalonia.Threading.Dispatcher.UIThread.Post(() =>
    {
      _restoringPosition = false;
      if (_editorActions == null || model != _viewModel || Editor.Document != model.Document || model.PendingLocation != null)
        return;

      var line = Editor.Document.GetLineByNumber(System.Math.Clamp(position.Line, 1, Editor.Document.LineCount));
      Editor.CaretOffset = line.Offset + System.Math.Clamp(position.Column - 1, 0, line.Length);

      foreach (var child in Editor.GetVisualDescendants())
      {
        if (child is ScrollViewer viewer)
        {
          viewer.Offset = new Vector(position.Horizontal, position.Vertical);
          break;
        }
      }
    }, Avalonia.Threading.DispatcherPriority.Loaded);
  }

  /// <summary>Waits for the selected dock tab to bind its document before scrolling.</summary>
  private void RevealLocation()
  {
    if (_viewModel?.PendingLocation is not { } item)
      return;

    Avalonia.Threading.Dispatcher.UIThread.Post(() =>
    {
      if (_editorActions is null || _viewModel is null || _viewModel.PendingLocation != item || Editor.Document != _viewModel.Document)
        return;

      _viewModel.PendingLocation = null;
      if (item.Line <= 0 || item.Line > Editor.Document.LineCount)
        return;

      var line = Editor.Document.GetLineByNumber(item.Line);
      var offset = line.Offset + System.Math.Clamp(item.Column - 1, 0, line.Length);

      if (Folding != null)
        foreach (var region in Folding.GetFoldingsContaining(offset))
          region.IsFolded = false;

      Editor.Select(offset, System.Math.Min(item.Length, Editor.Document.TextLength - offset));
      Editor.ScrollToLine(item.Line);
      Editor.TextArea.Caret.BringCaretToView();

      if (TopLevel.GetTopLevel(this) is Window window)
        window.Activate();

      Editor.TextArea.Focus();
    }, Avalonia.Threading.DispatcherPriority.Loaded);
  }

  /// <summary>Selects syntax highlighting for the current file and theme.</summary>
  private void UpdateHighlighting()
  {
    var bundle = _viewModel?.FileName is { Length: > 0 } fileName
      ? _addins?.GetEditorSyntaxBundleForFile(fileName)
      : null;

    Editor.SyntaxHighlighting = bundle is null
      ? null
      : EditorHighlighting.GetDefinition(bundle, IdeThemes.IsDark(ActualThemeVariant));
  }
}
