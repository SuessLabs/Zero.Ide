// Copyright Xeno Innovations, Inc. 2026
// See the LICENSE file in the project root for more information.

using System;
using System.Text;

namespace Zero.Ide.Extensibility.Formatting;

/// <summary>Normalizes leading indentation and line endings without rewriting instruction operands.</summary>
public abstract class WhitespaceFormatter : ICodeFormatter
{
  /// <summary>Normalizes indentation, trailing whitespace, and existing line separators.</summary>
  /// <param name="text">The full source text to format.</param>
  /// <param name="options">The effective indentation, trimming, and line-ending settings.</param>
  /// <returns>The formatted source with interior whitespace and final newline presence preserved.</returns>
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

      if (options.LineEndings == CodeFormattingOptions.LineEndingsPreserve)
        result.Append(text, end, start - end);
      else if (options.LineEndings == CodeFormattingOptions.LineEndingsLF)
        result.Append('\n');
      else if (options.LineEndings == CodeFormattingOptions.LineEndingsCR)
        result.Append('\r');
      else if (options.LineEndings == CodeFormattingOptions.LineEndingsCRLF)
        result.Append("\r\n");
      else
        result.Append("\r\n");
    }

    return result.ToString();
  }

  /// <summary>Checks whether the language provider handles a file type.</summary>
  /// <param name="extension">The filename suffix including the leading dot, or an empty string.</param>
  /// <returns>True if the provider formats this extension.</returns>
  public abstract bool Supports(string extension);
}
