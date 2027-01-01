// Copyright 2026-2027 Xeno Innovations, Inc.
// See the LICENSE file in the project root for more information.
// File: NsisProjectBinding.Productivity.cs

using System.Collections.Generic;
using System.Text.RegularExpressions;
using Zero.Ide.Extensibility.Editor;

namespace Zero.Ide.Addins.NsisLanguage;

/// <summary>Pairs NSIS block directives for folding and supplies installer script templates.</summary>
public sealed partial class NsisProjectBinding : IEditorProductivityProvider
{
  private static readonly EditorSnippet[] Templates =
  [
    new("section", "Installer section", "Section \"Install\"\n\t$end$\nSectionEnd"),
    new("function", "Installer function", "Function MyFunction\n\t$end$\nFunctionEnd"),
    new("macro", "Preprocessor macro", "!macro MyMacro\n\t$end$\n!macroend"),
    new("ifdef", "Conditional compilation block", "!ifdef FEATURE\n\t$end$\n!endif"),
  ];

  /// <inheritdoc />
  public IEnumerable<FoldRegion> GetFoldRegions(string path, string text)
  {
    var stack = new Stack<(string Close, int Start)>();
    foreach (Match match in BlockDirectiveRegex().Matches(text))
    {
      if (!match.Groups["directive"].Success)
        continue;

      var directive = match.Groups["directive"].Value.ToUpperInvariant();
      var close = directive switch
      {
        "SECTION" or "SECTIONGROUP" or "FUNCTION" or "!MACRO" => directive + "END",
        "!IF" or "!IFDEF" or "!IFNDEF" or "!IFMACRODEF" or "!IFMACRONDEF" => "!ENDIF",
        _ => null,
      };

      if (close != null)
        stack.Push((close, match.Index + match.Length));
      else if (stack.TryPeek(out var open) && open.Close == directive)
      {
        stack.Pop();
        yield return new(open.Start, match.Index + match.Length);
      }
    }
  }

  /// <inheritdoc />
  public IReadOnlyList<EditorSnippet> GetSnippets(string path) => Templates;

  /// <summary>Finds NSIS block headings and terminators while skipping multiline comments.</summary>
  /// <returns>A cached regex whose directive group contains the first command on a line.</returns>
  [GeneratedRegex(@"(?s:/\*.*?(?:\*/|\z))|^[ \t]*(?<directive>section(?:group)?(?:end)?|function(?:end)?|!macro(?:end)?|!if(?:n?def|macron?def)?|!endif)(?=[ \t\r\n]|$)[^\r\n]*",
    RegexOptions.IgnoreCase | RegexOptions.Multiline | RegexOptions.CultureInvariant)]
  private static partial Regex BlockDirectiveRegex();
}
