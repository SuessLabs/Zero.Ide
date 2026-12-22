// Copyright Xeno Innovations, Inc. 2026
// See the LICENSE file in the project root for more information.

using System;
using System.Threading;
using System.Threading.Tasks;

namespace Zero.Ide.Extensibility;

/// <summary>Supplies index operations for a saved change displayed in the editor.</summary>
public interface IEditorChangeStageProvider
{
  Task<EditorChangeStageActions?> GetStageActionsAsync(
    string filePath, string baseline, string savedText, EditorChangeRange range, CancellationToken cancellationToken);
}

/// <summary>Zero-based, half-open line ranges in the committed baseline and the saved file.</summary>
public readonly record struct EditorChangeRange(int BaselineStart, int BaselineEnd, int SavedStart, int SavedEnd);

/// <summary>Operations for the selected change, when available in the current index.</summary>
public sealed record EditorChangeStageActions(Func<CancellationToken, Task>? Stage, Func<CancellationToken, Task>? Unstage);
