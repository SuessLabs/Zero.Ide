// Copyright Xeno Innovations, Inc. 2026
// See the LICENSE file in the project root for more information.

using System.Threading;
using System.Threading.Tasks;

namespace Zero.Ide.Extensibility.Editor;

/// <summary>Supplies index operations for a saved change displayed in the editor.</summary>
public interface IEditorChangeStageProvider
{
  /// <summary>Determines which index operations are available for a saved change.</summary>
  /// <param name="filePath">Local path of the file containing the change.</param>
  /// <param name="baseline">Comparison text used to calculate the change markers.</param>
  /// <param name="savedText">File contents at the last save, excluding unsaved editor changes.</param>
  /// <param name="range">Corresponding line ranges in the baseline and saved text.</param>
  /// <param name="cancellationToken">Cancels the lookup of available operations.</param>
  /// <returns>A task yielding the available actions, or null when the change cannot be staged or unstaged.</returns>
  Task<EditorChangeStageActions?> GetStageActionsAsync(
    string filePath,
    string baseline,
    string savedText,
    EditorChangeRange range,
    CancellationToken cancellationToken);
}
