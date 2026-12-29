// Copyright Xeno Innovations, Inc. 2026
// See the LICENSE file in the project root for more information.

using System;
using System.IO;
using System.Text;
using System.Xml.Linq;

namespace Zero.Ide.Extensibility;

public interface ICodeFormatter
{
  bool Supports(string extension);
  string Format(string text, CodeFormattingOptions options);
}

public sealed record CodeFormattingOptions(int ColumnWidth, int TabWidth, int IndentWidth, string LineEndings, bool Spaces, bool Trim)
{
  public static CodeFormattingOptions Read(XElement? element)
  {
    var options = new CodeFormattingOptions(
      (int?)element?.Attribute("ColumnWidth") ?? 100,
      (int?)element?.Attribute("TabWidth") ?? 2,
      (int?)element?.Attribute("IndentWidth") ?? 2,
      (string?)element?.Attribute("LineEndings") ?? "Preserve",
      (bool?)element?.Attribute("Spaces") ?? true,
      (bool?)element?.Attribute("Trim") ?? true);
    if (options.ColumnWidth is < 20 or > 1000 || options.TabWidth is < 1 or > 16 || options.IndentWidth is < 1 or > 16 ||
        options.LineEndings is not ("Preserve" or "LF" or "CRLF"))
      throw new InvalidDataException("Use a column width of 20–1000, tab and indent widths of 1–16, and Preserve, LF or CRLF.");

    return options;
  }
}

/// <summary>Normalizes leading indentation and line endings without rewriting instruction operands.</summary>
public abstract class WhitespaceFormatter : ICodeFormatter
{
  public abstract bool Supports(string extension);

  public string Format(string text, CodeFormattingOptions options)
  {
    var result = new StringBuilder(text.Length);
    for (var start = 0; start < text.Length;)
    {
      var end = start;
      while (end < text.Length && text[end] is not ('\n' or '\r'))
        end++;
      var line = text.AsSpan(start, end - start);
      if (options.Trim)
        line = line.TrimEnd(" \t");

      var columns = 0;
      while (!line.IsEmpty && line[0] is ' ' or '\t')
      {
        columns += line[0] == ' ' ? 1 : options.TabWidth - columns % options.TabWidth;
        line = line[1..];
      }

      var indent = columns;
      if (!options.Spaces)
      {
        result.Append('\t', indent / options.TabWidth);
        indent %= options.TabWidth;
      }

      result.Append(' ', indent).Append(line);
      if (end == text.Length)
        break;

      start = end + (text[end] == '\r' && end + 1 < text.Length && text[end + 1] == '\n' ? 2 : 1);
      if (options.LineEndings == "Preserve")
        result.Append(text, end, start - end);
      else
        result.Append(options.LineEndings == "LF" ? "\n" : "\r\n");
    }

    return result.ToString();
  }
}
