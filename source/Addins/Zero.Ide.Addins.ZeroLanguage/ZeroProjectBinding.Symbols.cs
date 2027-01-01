// Copyright Xeno Innovations, Inc. 2026
// See the LICENSE file in the project root for more information.

using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using Zero.Ide.Extensibility.Projects;

namespace Zero.Ide.Addins.ZeroLanguage;

/// <summary>Indexes assembly labels, named data and imported functions and validates replacement names against assembly identifier and register rules.</summary>
public sealed partial class ZeroProjectBinding
{
  /// <inheritdoc />
  public StringComparer NameComparer => StringComparer.OrdinalIgnoreCase;

  /// <inheritdoc />
  public IEnumerable<SymbolOccurrence> IndexSymbols(string path, string text)
  {
    var instruction = true;
    var import = false;
    var library = false;

    for (var i = 0; i < text.Length;)
    {
      var start = i;
      var c = text[i++];
      if (c is '\n' or '\r')
      {
        instruction = true;
        import = library = false;
        continue;
      }

      if (c == '/' && i < text.Length && text[i] == '*')
      {
        var close = text.IndexOf("*/", i + 1, StringComparison.Ordinal);
        if (close < 0)
          yield break;

        if (text.AsSpan(i, close - i).IndexOfAny('\r', '\n') >= 0)
        {
          instruction = true;
          import = library = false;
        }

        i = close + 2;
        continue;
      }

      if (c == ';' || (c == '/' && i < text.Length && text[i] == '/'))
      {
        while (i < text.Length && text[i] is not ('\n' or '\r'))
          i++;

        continue;
      }

      if (c is '\'' or '"')
      {
        while (i < text.Length && text[i] is not ('\n' or '\r'))
          if (text[i++] == c)
            break;

        continue;
      }

      if (!IsPart(c))
        continue;

      while (i < text.Length && IsPart(text[i]))
        i++;

      var word = text[start..i];
      if (instruction)
      {
        var next = i;
        while (next < text.Length && text[next] is ' ' or '\t')
          next++;

        if (next < text.Length && text[next] == ':')
        {
          yield return new(word, start, "label", true);
          i = next + 1;
          continue;
        }

        instruction = false;
        if (NameComparer.Equals(word, "using") || NameComparer.Equals(word, "target") || NameComparer.Equals(word, "include"))
        {
          while (i < text.Length && text[i] is not ('\n' or '\r'))
            i++;

          continue;
        }

        if (NameComparer.Equals(word, "import"))
          import = library = true;
        else if (text.AsSpan(next).StartsWith("db", StringComparison.OrdinalIgnoreCase) &&
                 (next + 2 == text.Length || char.IsWhiteSpace(text[next + 2])))
        {
          yield return new(word, start, "label", true);
          i = next + 2;
        }

        continue;
      }

      if (library)
      {
        library = false;
        continue;
      }

      if (!char.IsDigit(c) && !RegisterNameRegex().IsMatch(word))
        yield return new(word, start, "label", import, !import);
    }
  }

  /// <inheritdoc />
  public bool IsValidRename(SymbolOccurrence symbol, string name) =>
    symbol.CanRename && SymbolIdentifierRegex().IsMatch(name) && !RegisterNameRegex().IsMatch(name);

  /// <summary>Identifies characters permitted inside assembly labels and numeric operands.</summary>
  /// <param name="value">Current character in the source buffer.</param>
  private static bool IsPart(char value) => char.IsLetterOrDigit(value) || value is '_' or '.';

  /// <summary>Identifies register names to exclude from symbol references and proposed label names.</summary>
  /// <returns>A cached, case-insensitive regex that matches a complete register name.</returns>
  [GeneratedRegex(@"\A(?:[er]?(?:[abcd]x|[sb]p|[sd]i)|[abcd][lh]|(?:xmm|r)(?:[0-9]|1[0-5])d?)\z",
    RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
  private static partial Regex RegisterNameRegex();

  /// <summary>Checks the syntax of a proposed assembly symbol name before rejecting reserved registers.</summary>
  /// <returns>A cached regex that accepts letters, underscores and periods, with decimal digits allowed after the first character.</returns>
  [GeneratedRegex(@"\A[\p{L}_.][\p{L}\p{Nd}_.]*\z")]
  private static partial Regex SymbolIdentifierRegex();
}
