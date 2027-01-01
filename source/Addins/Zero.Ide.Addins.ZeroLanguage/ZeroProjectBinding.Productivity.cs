// Copyright 2026-2027 Xeno Innovations, Inc.
// See the LICENSE file in the project root for more information.
// File: ZeroProjectBinding.Productivity.cs

using System.Collections.Generic;
using Zero.Ide.Extensibility.Editor;

namespace Zero.Ide.Addins.ZeroLanguage;

/// <summary>Groups assembly instructions under their labels and provides reusable ZASM instruction templates.</summary>
public sealed partial class ZeroProjectBinding : IEditorProductivityProvider
{
  private static readonly EditorSnippet[] Templates =
  [
    new("proc", "Procedure with a return instruction", "procedure:\n\t$end$\n\tret"),
    new("loop", "Counted loop using ECX", "mov ecx, 10\nrepeat:\n\t$end$\n\tdec ecx\n\tjnz repeat"),
    new("str", "Null-terminated byte string", "message db '$end$', 0"),
    new("target", "Select the compilation target", "#TARGET $end$"),
  ];

  /// <inheritdoc />
  public IEnumerable<FoldRegion> GetFoldRegions(string path, string text)
  {
    var start = -1;
    foreach (var item in IndexSymbols(path, text))
    {
      if (!item.IsDefinition || !item.CanRename)
        continue;

      var colon = item.Offset + item.Name.Length;
      while (colon < text.Length && text[colon] is ' ' or '\t')
        colon++;

      if (colon >= text.Length || text[colon] != ':')
        continue;

      var end = TrimEnd(text, item.Offset);
      if (start >= 0 && end > start)
        yield return new(start, end);

      start = text.IndexOfAny(['\r', '\n'], colon);
    }

    var last = TrimEnd(text, text.Length);
    if (start >= 0 && last > start)
      yield return new(start, last);
  }

  /// <inheritdoc />
  public IReadOnlyList<EditorSnippet> GetSnippets(string path) => Templates;

  /// <summary>Leaves blank lines and the next label's indentation outside the folded span.</summary>
  /// <param name="text">Source snapshot.</param>
  /// <param name="end">Next label or end of the document.</param>
  private static int TrimEnd(string text, int end)
  {
    while (end > 0 && char.IsWhiteSpace(text[end - 1]))
      end--;

    return end;
  }
}
