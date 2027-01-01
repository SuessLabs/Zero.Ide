// Copyright Xeno Innovations, Inc. 2026
// See the LICENSE file in the project root for more information.

using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using Zero.Ide.Extensibility.Projects;

namespace Zero.Ide.Addins.NsisLanguage;

/// <summary>Indexes NSIS functions, macros, defines, variables and scoped jump labels and validates proposed symbol names.</summary>
public sealed partial class NsisProjectBinding
{
  private static readonly Regex Identifier = SymbolIdentifierRegex();

  private static readonly Regex Tokens = SymbolTokenRegex();

  /// <inheritdoc />
  public StringComparer NameComparer => StringComparer.OrdinalIgnoreCase;

  /// <inheritdoc />
  public IEnumerable<SymbolOccurrence> IndexSymbols(string path, string text)
  {
    var command = "";
    var scope = "global";
    var quote = '\0';
    var block = false;
    var comment = false;
    var argument = 0;

    foreach (Match match in Tokens.Matches(text))
    {
      var word = match.Value;

      if (word[0] is '\r' or '\n')
      {
        command = "";
        argument = 0;
        comment = false;
        quote = '\0';
        continue;
      }

      if (comment)
        continue;

      if (block)
      {
        block = word != "*/";
        continue;
      }

      if (quote == '\0' && word is "/*" or ";" or "#")
      {
        block = word == "/*";
        comment = !block;
        continue;
      }

      if (quote == '\0' && command.Length != 0 && match.Index > 0 && char.IsWhiteSpace(text[match.Index - 1]))
        argument++;

      if (word[0] is '"' or '\'' or '`')
      {
        if (quote == '\0' || quote == word[0])
          quote = quote == '\0' ? word[0] : '\0';

        continue;
      }

      if (match.Groups["define"] is { Success: true } define)
        yield return new(define.Value, define.Index, "define", false);
      else if (match.Groups["variable"] is { Success: true } variable)
        yield return new(variable.Value, variable.Index, "variable", false);
      else if (quote == '\0' && word[0] is not (';' or '#' or '/' or '$'))
      {
        if (command.Length == 0)
        {
          if (word.EndsWith(':'))
          {
            yield return new(word[..^1], match.Index, scope, true);
            continue;
          }

          command = word.ToUpperInvariant();
          if (command is "FUNCTIONEND" or "SECTIONEND")
            scope = "global";
          else if (command == "SECTION")
            scope = path + ":" + match.Index;

          continue;
        }

        if (match.Index > 0 && text[match.Index - 1] == '/')
          continue;

        var kind = command switch
        {
          "FUNCTION" or "CALL" or "GETFUNCTIONADDRESS" => "function",
          "!MACRO" or "!INSERTMACRO" => "macro",
          "!DEFINE" or "!UNDEF" or "!IFDEF" or "!IFNDEF" => "define",
          "VAR" => "variable",
          "GOTO" or "IFERRORS" => scope,
          "IFFILEEXISTS" when argument > 1 => scope,
          "STRCMP" or "STRCMPS" or "INTCMP" or "INTCMPU" when argument > 2 => scope,
          _ => null,
        };

        if (kind == null)
          continue;

        var declaration = command is "FUNCTION" or "!DEFINE" or "!MACRO" or "VAR";
        if (command == "FUNCTION")
          scope = path + ":" + match.Index;

        yield return new(word, match.Index, kind, declaration, !word.StartsWith('.') || kind != "function");
        if (kind != scope)
          command = "-";
      }
    }
  }

  /// <inheritdoc />
  public bool IsValidRename(SymbolOccurrence symbol, string name) =>
    Identifier.IsMatch(name) && (symbol.Kind != "variable" ||
      !ReservedVariableRegex().IsMatch(name));

  /// <summary>Checks the syntax of a proposed NSIS symbol name before applying rename rules.</summary>
  /// <returns>
  ///   A cached regex that matches an entire name starting with an ASCII letter, underscore or period
  ///   and continuing with word characters or periods.
  /// </returns>
  [GeneratedRegex(@"\A[a-zA-Z_.][\w.]*\z")]
  private static partial Regex SymbolIdentifierRegex();

  /// <summary>Identifies the tokens used to index NSIS symbols and track comments and quoted strings.</summary>
  /// <returns>A cached regex whose <c>define</c> and <c>variable</c> groups capture reference names without their surrounding syntax.</returns>
  [GeneratedRegex("""/\*|\*/|[;#\r\n]|\$\$|[$]\\["'`]|["'`]|\$\{(?<define>[\w.-]+)\}|\$(?<variable>[\w.]+)|!?[\w.]+(?:-[\w.]+)*:?""")]
  private static partial Regex SymbolTokenRegex();

  /// <summary>Detects register names and built-in NSIS variable names that the rename operation rejects.</summary>
  /// <returns>A cached, case-insensitive regex that matches a reserved name without its leading dollar sign.</returns>
  [GeneratedRegex(@"\A(?:[rR]?\d|INSTDIR|OUTDIR|CMDLINE|LANGUAGE|TEMP|EXEDIR)\z", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
  private static partial Regex ReservedVariableRegex();
}
