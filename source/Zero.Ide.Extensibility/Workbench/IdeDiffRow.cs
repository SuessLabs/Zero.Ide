// Copyright Xeno Innovations, Inc. 2026
// See the LICENSE file in the project root for more information.

namespace Zero.Ide.Extensibility.Workbench;

/// <summary>Contains one aligned row of a side-by-side diff.</summary>
/// <param name="Left">The original line and line number, or an empty string.</param>
/// <param name="Right">The modified line and line number, or an empty string.</param>
/// <param name="Removed">Whether the original line was removed.</param>
/// <param name="Added">Whether the modified line was added.</param>
public sealed record IdeDiffRow(string Left, string Right, bool Removed = false, bool Added = false);
