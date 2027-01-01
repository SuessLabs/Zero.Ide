// Copyright 2026-2027 Xeno Innovations, Inc.
// See the LICENSE file in the project root for more information.
// File: EditorViewModel.Productivity.cs

using System;
using System.Collections.Generic;
using AvaloniaEdit.Document;

namespace Zero.Ide.ViewModels.Editor;

/// <summary>Tracks document bookmarks across edits and routes folding and snippet requests to the attached view.</summary>
public partial class EditorViewModel
{
  private readonly List<TextAnchor> _bookmarks = [];

  internal event Action<bool?>? FoldRequested;

  internal event Action? SnippetRequested;

  /// <summary>Gets the document anchors that track bookmarked lines during edits.</summary>
  internal IReadOnlyList<TextAnchor> Bookmarks => _bookmarks;

  /// <summary>Gets the offsets of collapsed headings while the document has no attached text view.</summary>
  internal HashSet<int> CollapsedHeadings { get; } = [];

  /// <summary>Gets distinct bookmark lines in document order for navigation and workspace persistence.</summary>
  internal List<int> BookmarkLines()
  {
    var lines = new SortedSet<int>();
    foreach (var anchor in _bookmarks)
      if (!anchor.IsDeleted)
        lines.Add(anchor.Line);

    return [.. lines];
  }

  /// <summary>Requests a folding change in the active text view.</summary>
  /// <param name="collapse">True to collapse all, false to expand all, or null to toggle the current block.</param>
  internal void Fold(bool? collapse) => FoldRequested?.Invoke(collapse);

  /// <summary>Checks whether the gutter should display a bookmark.</summary>
  /// <param name="line">One-based line number.</param>
  internal bool HasBookmark(int line) => _bookmarks.Exists(anchor => !anchor.IsDeleted && anchor.Line == line);

  /// <summary>Requests the active language's snippet picker for a writable editor.</summary>
  internal void InsertSnippet()
  {
    if (!IsDebugReadOnly)
      SnippetRequested?.Invoke();
  }

  /// <summary>Recreates valid bookmark anchors after a document is loaded or clears them when no lines are supplied.</summary>
  /// <param name="lines">One-based line numbers from the previous snapshot.</param>
  internal void RestoreBookmarks(List<int>? lines)
  {
    _bookmarks.Clear();
    if (lines != null)
      foreach (var line in new HashSet<int>(lines))
        if (line > 0 && line <= Document.LineCount)
          AddBookmark(line);

    RaisePropertyChanged(nameof(Bookmarks));
  }

  /// <summary>Adds or removes the bookmark at the requested line without modifying the source text.</summary>
  /// <param name="line">One-based line number.</param>
  internal void ToggleBookmark(int line)
  {
    if (line < 1 || line > Document.LineCount)
      return;

    if (_bookmarks.RemoveAll(anchor => !anchor.IsDeleted && anchor.Line == line) == 0)
      AddBookmark(line);

    RaisePropertyChanged(nameof(Bookmarks));
  }

  /// <summary>Anchors a bookmark to the start of its line so inserted lines move the marker.</summary>
  /// <param name="line">One-based line number.</param>
  private void AddBookmark(int line)
  {
    var anchor = Document.CreateAnchor(Document.GetLineByNumber(line).Offset);
    anchor.MovementType = AnchorMovementType.AfterInsertion;
    _bookmarks.Add(anchor);
  }
}
