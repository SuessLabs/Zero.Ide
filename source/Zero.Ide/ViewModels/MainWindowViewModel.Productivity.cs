// Copyright 2026-2027 Xeno Innovations, Inc.
// See the LICENSE file in the project root for more information.
// File: MainWindowViewModel.Productivity.cs

using System;
using Prism.Commands;

namespace Zero.Ide.ViewModels;

/// <summary>Exposes folding, snippet and bookmark commands and navigates bookmarks across open editor tabs.</summary>
public partial class MainWindowViewModel
{
  /// <summary>Gets the command that removes bookmarks from all open editors.</summary>
  public DelegateCommand CmdClearBookmarks { get; }

  /// <summary>Gets the command that collapses all regions in the current editor.</summary>
  public DelegateCommand CmdFoldAll { get; }

  /// <summary>Gets the command that opens or expands a language snippet.</summary>
  public DelegateCommand CmdInsertSnippet { get; }

  /// <summary>Gets the command that jumps to the following bookmark.</summary>
  public DelegateCommand CmdNextBookmark { get; }

  /// <summary>Gets the command that jumps to the preceding bookmark.</summary>
  public DelegateCommand CmdPreviousBookmark { get; }

  /// <summary>Gets the command that marks or unmarks the current line.</summary>
  public DelegateCommand CmdToggleBookmark { get; }

  /// <summary>Gets the command that toggles the current folding region.</summary>
  public DelegateCommand CmdToggleFold { get; }

  /// <summary>Gets the command that expands all regions in the current editor.</summary>
  public DelegateCommand CmdUnfoldAll { get; }

  /// <summary>Removes bookmarks from all open documents.</summary>
  private void ClearBookmarks()
  {
    foreach (var tab in Documents)
      tab.Editor.RestoreBookmarks(null);
  }

  /// <summary>Creates a command available while an editor is active and the shell is idle.</summary>
  /// <param name="action">Operation on the active editor.</param>
  private DelegateCommand EditorCommand(Action action) =>
    new DelegateCommand(action, () => HasActiveDocument && !IsBusy)
      .ObservesProperty(() => HasActiveDocument).ObservesProperty(() => IsBusy);

  /// <summary>Enables commands only for file types with a language productivity provider.</summary>
  /// <param name="action">Operation handled by the attached editor.</param>
  /// <param name="requiresWrite">Whether the command requires a writable document.</param>
  private DelegateCommand LanguageCommand(Action action, bool requiresWrite = false) =>
    new DelegateCommand(action, () => HasActiveDocument && !IsBusy && (!requiresWrite || !Editor.IsDebugReadOnly) &&
      Workspaces.Bindings.Productivity(Editor.FileName) != null)
      .ObservesProperty(() => HasActiveDocument).ObservesProperty(() => IsBusy)
      .ObservesProperty(() => Editor.FileName).ObservesProperty(() => Editor.IsDebugReadOnly);

  /// <summary>Walks open tabs in either direction, wrapping once to include marks before the starting position.</summary>
  /// <param name="direction">One for forward navigation or negative one for backward navigation.</param>
  private void NavigateBookmark(int direction)
  {
    if (ActiveDocument is not { } current)
      return;

    var index = Documents.IndexOf(current);
    for (var step = 0; step <= Documents.Count; step++)
    {
      var tab = Documents[(index + Documents.Count + step * direction) % Documents.Count];
      var lines = tab.Editor.BookmarkLines();
      if (direction < 0)
        lines.Reverse();

      foreach (var line in lines)
      {
        if (step == 0 && (line - current.Editor.CaretLine) * direction <= 0)
          continue;

        DockFactory.Activate(tab);
        tab.Editor.NavigateTo(line);
        return;
      }
    }

    Status = "No bookmarks in open documents.";
  }
}
