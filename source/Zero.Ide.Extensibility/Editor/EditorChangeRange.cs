// Copyright Xeno Innovations, Inc. 2026
// See the LICENSE file in the project root for more information.

namespace Zero.Ide.Extensibility.Editor;

/// <summary>Zero-based, half-open line ranges in the committed baseline and the saved file.</summary>
/// <param name="BaselineStart">Zero-based first affected line in the baseline.</param>
/// <param name="BaselineEnd">Exclusive end of the baseline range. Equal to the start for an insertion.</param>
/// <param name="SavedStart">Zero-based first affected line in the saved text.</param>
/// <param name="SavedEnd">Exclusive end of the saved range. Equal to the start for a deletion.</param>
public readonly record struct EditorChangeRange(int BaselineStart, int BaselineEnd, int SavedStart, int SavedEnd);
