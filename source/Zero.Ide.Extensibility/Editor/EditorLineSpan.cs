// Copyright Xeno Innovations, Inc. 2026
// See the LICENSE file in the project root for more information.

namespace Zero.Ide.Extensibility.Editor;

/// <summary>A zero-based range in a single document line.</summary>
/// <param name="Start">Zero-based character offset within the line.</param>
/// <param name="Length">Number of characters in the span.</param>
public readonly record struct EditorLineSpan(int Start, int Length)
{
  /// <summary>Gets the exclusive end offset within the line.</summary>
  public int End => Start + Length;
}
