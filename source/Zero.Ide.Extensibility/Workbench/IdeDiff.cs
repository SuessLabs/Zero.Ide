// Copyright Xeno Innovations, Inc. 2026
// See the LICENSE file in the project root for more information.

using System.Collections.Generic;

namespace Zero.Ide.Extensibility.Workbench;

/// <summary>Describes the contents of an aligned, read-only diff.</summary>
/// <param name="LeftTitle">The label for the original version.</param>
/// <param name="RightTitle">The label for the modified version.</param>
/// <param name="Rows">The aligned lines to display.</param>
public sealed record IdeDiff(string LeftTitle, string RightTitle, IReadOnlyList<IdeDiffRow> Rows);
