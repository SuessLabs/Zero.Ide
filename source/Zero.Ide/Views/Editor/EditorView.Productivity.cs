// Copyright 2026-2027 Xeno Innovations, Inc.
// See the LICENSE file in the project root for more information.
// File: EditorView.Productivity.cs

using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Avalonia.Threading;
using AvaloniaEdit.Document;
using AvaloniaEdit.Folding;
using Zero.Ide.Extensibility.Editor;

namespace Zero.Ide.Views.Editor;

/// <summary>Connects language snippets and debounced folding updates to the currently displayed document.</summary>
public partial class EditorView
{
  private readonly DispatcherTimer _foldTimer = new() { Interval = TimeSpan.FromMilliseconds(300) };
  private TextDocument? _foldDocument;
  private int _generation;
  private bool _pendingFold;
  private IEditorProductivityProvider? _provider;
  private bool? _requestedFold;
  private bool _updating;

  /// <summary>Gets the folding manager installed for the current language, if any.</summary>
  internal FoldingManager? Folding { get; private set; }

  /// <summary>Changes the entire outline or the smallest region containing the caret line.</summary>
  /// <param name="collapse">Requested all-region state, or null for the current block.</param>
  private void ApplyFolds(bool? collapse)
  {
    _pendingFold = false;
    if (Folding == null)
      return;

    var line = Editor.Document.GetLineByOffset(Editor.CaretOffset);
    FoldingSection? current = null;
    foreach (var region in Folding.AllFoldings)
    {
      if (collapse.HasValue)
        region.IsFolded = collapse.Value;
      else if (region.StartOffset <= line.EndOffset && region.EndOffset > line.Offset &&
               (current == null || region.StartOffset > current.StartOffset))
        current = region;
    }

    current?.IsFolded = !current.IsFolded;
  }

  /// <summary>Defers commands until the current document has been indexed.</summary>
  /// <param name="collapse">True to fold all, false to expand all, or null to toggle the innermost block.</param>
  private void ChangeFolds(bool? collapse)
  {
    if (_provider == null)
      return;

    if (_updating || _foldTimer.IsEnabled || Folding == null)
    {
      _pendingFold = true;
      _requestedFold = collapse;
      return;
    }

    ApplyFolds(collapse);
  }

  /// <summary>Attaches editor commands and waits for the document binding before installing the folding margin.</summary>
  private void ConnectProductivity()
  {
    DisconnectProductivity();
    if (_editorActions == null || _viewModel is not { } model)
      return;

    // Register folding & snippet requests for the current document.
    // These events are raised by the view model when the document is ready.
    model.FoldRequested += ChangeFolds;
    model.SnippetRequested += ShowSnippets;

    _provider = _addins?.Workspaces.Bindings.Productivity(model.FileName);
    if (_provider == null)
      return;

    var generation = _generation;
    Dispatcher.UIThread.Post(() =>
    {
      if (generation != _generation || Editor.Document != model.Document)
        return;

      Folding = FoldingManager.Install(Editor.TextArea);
      _foldDocument = model.Document;

      Editor.TextChanged += ScheduleFolding;
      _foldTimer.Tick += RefreshFoldingAsync;

      RefreshFoldingAsync(null, EventArgs.Empty);
    }, DispatcherPriority.Loaded);
  }

  /// <summary>Detaches the old language and invalidates any outstanding parse before recycling a tab.</summary>
  private void DisconnectProductivity()
  {
    _generation++;
    _pendingFold = false;
    _foldTimer.Stop();

    _foldTimer.Tick -= RefreshFoldingAsync;
    Editor.TextChanged -= ScheduleFolding;

    _viewModel?.FoldRequested -= ChangeFolds;
    _viewModel?.SnippetRequested -= ShowSnippets;

    _provider = null;

    if (Folding != null)
    {
      if (_viewModel is { } model && model.Document == _foldDocument)
      {
        model.CollapsedHeadings.Clear();
        foreach (var region in Folding.AllFoldings)
          if (region.IsFolded)
            model.CollapsedHeadings.Add(region.StartOffset);
      }

      FoldingManager.Uninstall(Folding);
      Folding = null;
      _foldDocument = null;
    }
  }

  /// <summary>Computes fold spans off the UI thread and discards results for superseded text.</summary>
  /// <param name="sender">Delay timer or null for the initial parse.</param>
  /// <param name="args">Timer notification.</param>
  private async void RefreshFoldingAsync(object? sender, EventArgs args)
  {
    if (_updating)
      return;

    _foldTimer.Stop();
    if (_provider is not { } provider || Folding == null || _viewModel is not { } model)
      return;

    _updating = true;
    var generation = _generation;
    try
    {
      var snapshot = model.Document.CreateSnapshot();
      var path = model.FileName;
      var regions = await Task.Run(() =>
      {
        var result = new List<NewFolding>();
        foreach (var span in provider.GetFoldRegions(path, snapshot.Text))
          if (span.Start >= 0 && span.End > span.Start && span.End <= snapshot.TextLength)
            result.Add(new NewFolding(span.Start, span.End));

        result.Sort((a, b) => a.StartOffset.CompareTo(b.StartOffset));
        return result;
      });

      if (generation != _generation || Folding == null || Editor.Document != model.Document)
        return;

      if (model.CollapsedHeadings.Count > 0)
      {
        foreach (var region in regions)
          region.DefaultClosed = model.CollapsedHeadings.Contains(region.StartOffset);

        model.CollapsedHeadings.Clear();
      }

      Folding.UpdateFoldings(regions, -1);
      if (_pendingFold)
        ApplyFolds(_requestedFold);
    }
    catch (Exception ex)
    {
      System.Diagnostics.Trace.TraceWarning($"Could not update folding regions: {ex.Message}");
    }
    finally
    {
      _updating = false;
      if (generation != _generation && Folding != null && !_foldTimer.IsEnabled)
        _foldTimer.Start();
    }
  }

  /// <summary>Restarts the delay so a burst of keystrokes triggers one background parse.</summary>
  /// <param name="sender">Active text editor.</param>
  /// <param name="args">Change notification.</param>
  private void ScheduleFolding(object? sender, EventArgs args)
  {
    _generation++;
    _foldTimer.Stop();
    _foldTimer.Start();
  }

  /// <summary>Opens the snippet list for the attached language.</summary>
  private void ShowSnippets()
  {
    if (_provider != null && _viewModel is { } model)
      _intelliSense.ShowSnippets(_provider.GetSnippets(model.FileName));
  }
}
