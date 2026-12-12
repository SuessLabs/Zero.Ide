// Copyright Xeno Innovations, Inc. 2026
// See the LICENSE file in the project root for more information.

using System;
using System.Text.RegularExpressions;
using AvaloniaEdit.Document;
using AvaloniaEdit.Highlighting;

namespace Zero.Ide.IntelliSense;

internal readonly record struct ZasmInstructionContext(int Offset, string Text)
{
  private const string Label = @"[\p{L}_.][\p{L}\p{Nd}_.]*";

  // The assembler also accepts "name db ..." without a colon.
  private static readonly Regex Statement = new(
    @"^(?>[ \t]*(?:" + Label + @"(?:[ \t]*:|(?=[ \t]+db(?:[ \t]|$)))[ \t]*)?)" +
    @"(?<mnemonic>[a-z][a-z0-9]*|$)(?=[ \t]|$)",
    RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

  public int EndOffset => Offset + Text.Length;

  public static ZasmInstructionContext? Find(TextDocument document, DocumentHighlighter highlighter, int offset)
  {
    var line = document.GetLineByOffset(offset);
    var text = document.GetText(line);
    var sections = highlighter.HighlightLine(line.LineNumber).Sections;
    if (offset == line.EndOffset && !highlighter.GetSpanStack(line.LineNumber).IsEmpty)
      return null;

    var statement = text.ToCharArray();

    foreach (var section in sections)
    {
      if (section.Color.Name != "Comment")
        continue;

      var comment = text.AsSpan(section.Offset - line.Offset, section.Length);
      var end = section.Offset + section.Length;
      var lineComment = comment.StartsWith(";") || comment.StartsWith("//");
      if (offset >= section.Offset && (offset < end || (offset == end && lineComment)))
        return null;

      // A comment before the statement may span earlier lines. Preserve absolute offsets.
      statement.AsSpan(section.Offset - line.Offset, section.Length).Fill(' ');
    }

    var match = Statement.Match(new string(statement));
    if (!match.Success)
      return null;

    var mnemonic = match.Groups["mnemonic"];
    var start = line.Offset + mnemonic.Index;
    if (offset < start || offset > start + mnemonic.Length)
      return null;

    return new(start, mnemonic.Value);
  }
}
