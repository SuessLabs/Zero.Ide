// Copyright Xeno Innovations, Inc. 2026
// See the LICENSE file in the project root for more information.

using System;

namespace Zero.Ide.Services.Editor;

/// <summary>Exposes editing operations supported by the attached text control.</summary>
public interface IEditorActions
{
  /// <summary>Raised when the availability of editor commands changes.</summary>
  event EventHandler? StateChanged;

  /// <summary>Gets whether the current selection can be copied.</summary>
  bool CanCopy { get; }

  /// <summary>Gets whether the selection can be removed and copied.</summary>
  bool CanCut { get; }

  /// <summary>Gets whether clipboard text can be inserted.</summary>
  bool CanPaste { get; }

  /// <summary>Gets whether an undone edit can be reapplied.</summary>
  bool CanRedo { get; }

  /// <summary>Gets whether the control can search its text.</summary>
  bool CanSearch { get; }

  /// <summary>Gets whether the last edit can be reversed.</summary>
  bool CanUndo { get; }

  /// <summary>Gets the selected span, or the caret offset for an empty selection.</summary>
  (int Start, int Length) Selection => default;

  /// <summary>Copies the selection to the clipboard.</summary>
  void Copy();

  /// <summary>Copies the selection to the clipboard and removes it from the buffer.</summary>
  void Cut();

  /// <summary>Selects the next occurrence of the search text.</summary>
  /// <param name="text">Text to locate in the active buffer.</param>
  void FindNext(string text);

  /// <summary>Inserts clipboard contents at the current selection.</summary>
  void Paste();

  /// <summary>Reapplies the most recently undone edit.</summary>
  void Redo();

  /// <summary>Reverses the most recent edit.</summary>
  void Undo();
}
