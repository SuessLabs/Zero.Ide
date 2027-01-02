// Copyright Xeno Innovations, Inc. 2026
// See the LICENSE file in the project root for more information.

using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using Prism.Commands;
using Zero.Ide.Services.Editor;

namespace Zero.Ide.ViewModels;

/// <summary>Maintains back and forward history for editor jumps and restores the destination tab and caret position.</summary>
public partial class MainWindowViewModel
{
  private readonly List<NavigationLocation> _back = [];
  private readonly List<NavigationLocation> _forward = [];

  /// <summary>Gets the command that returns to the source of a navigation jump.</summary>
  public DelegateCommand CmdNavigateBack { get; }

  /// <summary>Gets the command that revisits the last destination after navigating back.</summary>
  public DelegateCommand CmdNavigateForward { get; }

  /// <summary>Appends a location to a bounded navigation history.</summary>
  /// <param name="history">Direction receiving the new location.</param>
  /// <param name="location">Position being left.</param>
  private static void Remember(List<NavigationLocation> history, NavigationLocation location)
  {
    if (history.Count == 100)
      history.RemoveAt(0);

    history.Add(location);
  }

  /// <summary>Captures a jump location without retaining the document or its text.</summary>
  private NavigationLocation? CurrentLocation() => ActiveDocument is { } tab
    ? new(tab.Editor.LocalFilePath ?? tab.Editor.FileName, tab.Id, tab.Editor.CaretLine, tab.Editor.CaretColumn)
    : null;

  /// <summary>Revisits the latest available location, clamping the caret after document edits.</summary>
  /// <param name="from">Locations to revisit.</param>
  /// <param name="to">Return history for the opposite direction.</param>
  private async Task NavigateHistoryAsync(List<NavigationLocation> from, List<NavigationLocation> to)
  {
    var origin = CurrentLocation();
    while (from.Count > 0)
    {
      var item = from[^1];
      from.RemoveAt(from.Count - 1);
      var tab = FindSearchTab(new SearchSource(item.Path, item.TabId, ""));
      if (tab == null && Path.IsPathFullyQualified(item.Path) && File.Exists(item.Path) &&
          await _dialogs.GetLocalFileAsync(item.Path) is { } file)
      {
        await OpenDocumentAsync(file);
        tab = FindSourceDocument(item.Path);
      }

      if (tab == null)
        continue;

      if (origin.HasValue)
        Remember(to, origin.Value);

      DockFactory.Activate(tab);
      var line = Math.Clamp(item.Line, 1, tab.Editor.Document.LineCount);
      tab.Editor.NavigateTo(line, Math.Clamp(item.Column, 1, tab.Editor.Document.GetLineByNumber(line).Length + 1));
      break;
    }

    UpdateHistoryCommands();
  }

  /// <summary>Updates both menu items after navigation or workspace close.</summary>
  private void UpdateHistoryCommands()
  {
    CmdNavigateBack.RaiseCanExecuteChanged();
    CmdNavigateForward.RaiseCanExecuteChanged();
  }

  /// <summary>Identifies a document and its caret at the time of a navigation jump.</summary>
  /// <param name="Path">Absolute file path or untitled editor name.</param>
  /// <param name="TabId">Original tab identifier for locating documents still open.</param>
  /// <param name="Line">One-based caret line.</param>
  /// <param name="Column">One-based caret column.</param>
  private readonly record struct NavigationLocation(string Path, string? TabId, int Line, int Column);
}
