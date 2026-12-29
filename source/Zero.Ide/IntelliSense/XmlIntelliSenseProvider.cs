// Copyright Xeno Innovations, Inc. 2026
// See the LICENSE file in the project root for more information.

using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using Zero.Ide.Extensibility.Editor;

namespace Zero.Ide.IntelliSense;

/// <summary>Suggests XML names from the associated schema or document, and predefined XML entities.</summary>
public sealed class XmlIntelliSenseProvider : IEditorIntelliSenseProvider
{
  private const string Name = @"[\p{L}_:][\p{L}\p{N}\p{M}_.:\-]*";

  // Keep incomplete tags available while typing. Treat quoted values and markup
  // declarations as units so embedded delimiters cannot change the element stack.
  private static readonly Regex Markup = new(
    """
    (?<skip> <!-- .*? (?: --> | \z )
          | <!\[CDATA\[ .*? (?: \]\]> | \z )
          | <\? .*? (?: \?> | \z )
          | <! (?: "[^"]*" | '[^']*' | \[.*?(?:\]|\z) | [^"'\[>] )* (?: > | \z ) )
    | < (?<close>/?) (?<tag>NAME)?
      (?> (?<value>"[^"]*(?:"|\z)|'[^']*(?:'|\z)) | (?<attr>NAME) | [^<>"'] )*
      (?<end>>)?
    """.Replace("NAME", Name),
    RegexOptions.IgnorePatternWhitespace | RegexOptions.Singleline | RegexOptions.Compiled);

  private static readonly EditorCompletionItem[] Entities =
  [
    new("amp;", "&amp;", ["Ampersand (&)"]),
    new("lt;", "&lt;", ["Less than (<)"]),
    new("gt;", "&gt;", ["Greater than (>)"]),
    new("quot;", "&quot;", ["Double quote (\")"]),
    new("apos;", "&apos;", ["Apostrophe (')"]),
  ];

  private readonly XmlSchemaCompletions _schemas = new();

  public string FileExtension => string.Empty;

  public IReadOnlyList<string> FileExtensions => [];

  public EditorCompletionList? GetCompletions(EditorIntelliSenseQuery query)
  {
    var line = query.Line;
    var start = query.Column;
    if ((uint)start > line.Length)
      return null;

    while (start > 0 && IsNameCharacter(line[start - 1]))
      start--;

    var end = query.Column;
    while (end < line.Length && IsNameCharacter(line[end]))
      end++;

    var range = new EditorLineSpan(start, end - start);
    var text = query.DocumentText ?? line;
    var offset = query.DocumentOffset ?? (text.EndsWith(line, StringComparison.Ordinal)
      ? text.Length - line.Length + query.Column : query.Column);
    var position = offset - query.Column + start;
    if (position <= 0 || position > text.Length)
      return null;

    var preceding = text[position - 1];
    var entity = preceding == '&';
    if (!entity && preceding is not ('<' or '/') && !char.IsWhiteSpace(preceding))
      return null;

    var elements = new HashSet<string>(StringComparer.Ordinal);
    var open = new Stack<Match>();
    Match? current = null;
    var matches = Markup.Matches(text);
    foreach (Match match in matches)
    {
      if (match.Index >= position && preceding != '<')
        break;

      var limit = match.Index + match.Length;
      if (match.Index < position && (position < limit || (position == limit && text[limit - 1] != '>')))
      {
        if (match.Groups["skip"].Success)
          return null;

        current = match;
      }

      var name = match.Groups["tag"].Value;
      if (name.Length == 0 || match.Groups["close"].Length != 0)
      {
        if (limit <= position && name.Length > 0 && open.TryPeek(out var parent) && parent.Groups["tag"].Value == name)
          open.Pop();

        continue;
      }

      if (preceding == '<' && match.Groups["tag"].Index != position)
        elements.Add(name);

      if (limit <= position && match.Groups["end"].Success && text[limit - 2] != '/')
        open.Push(match);
    }

    if (entity)
    {
      if (end < line.Length && line[end] == ';')
        range = new EditorLineSpan(start, range.Length + 1);

      return new(range, Entities, StringComparison.Ordinal) { TriggerOnEmptyPrefix = true };
    }

    if (current is null)
      return null;

    if (position == current.Index + 1)
    {
      var children = _schemas.GetNames(query.DocumentPath, open, current, attributes: false);
      return Suggestions(range, children ?? elements, "XML element");
    }

    if (preceding == '/' && position == current.Index + 2 && open.TryPeek(out var closing))
      return Suggestions(range, [closing.Groups["tag"].Value], "Closing element");

    var tag = current.Groups["tag"].Value;
    if (tag.Length == 0 || current.Groups["close"].Length != 0 || !char.IsWhiteSpace(preceding))
      return null;

    foreach (Capture value in current.Groups["value"].Captures)
      if (value.Index < position && position <= value.Index + value.Length)
        return null;

    var attributes = _schemas.GetNames(query.DocumentPath, open, current, attributes: true)
      ?? DocumentAttributes(matches, current, tag);
    foreach (Capture attribute in current.Groups["attr"].Captures)
      if (attribute.Index != position)
        attributes.Remove(attribute.Value);

    return Suggestions(range, attributes, $"Attribute of <{tag}>");
  }

  private static HashSet<string> DocumentAttributes(MatchCollection matches, Match current, string tag)
  {
    var attributes = new HashSet<string>(StringComparer.Ordinal) { "xml:lang", "xml:space", "xmlns" };
    foreach (Match match in matches)
      if (match.Index != current.Index && match.Groups["tag"].Value == tag)
        foreach (Capture attribute in match.Groups["attr"].Captures)
          attributes.Add(attribute.Value);

    return attributes;
  }

  private static bool IsNameCharacter(char c) => char.IsLetterOrDigit(c) || c is '_' or ':' or '-' or '.';

  private static EditorCompletionList? Suggestions(EditorLineSpan range, IEnumerable<string> names, string description)
  {
    var items = new List<EditorCompletionItem>();
    foreach (var name in names)
      items.Add(new(name, name, [description]));

    items.Sort(static (left, right) => string.CompareOrdinal(left.Text, right.Text));
    return items.Count == 0 ? null : new(range, items, StringComparison.Ordinal) { TriggerOnEmptyPrefix = true };
  }
}
