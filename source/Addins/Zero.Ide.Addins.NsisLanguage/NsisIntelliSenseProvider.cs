// Copyright Xeno Innovations, Inc. 2026
// See the LICENSE file in the project root for more information.

using System;
using System.Collections.Generic;
using Zero.Ide.Extensibility.Editor;

namespace Zero.Ide.Addins.NsisLanguage;

/// <summary>Provides case-sensitive nsL completions.</summary>
public sealed class NslIntelliSenseProvider() : NsisIntelliSenseProvider(assembler: true)
{
}

/// <summary>Provides commands, signatures, and variables for NSIS scripts and headers.</summary>
public class NsisIntelliSenseProvider : IEditorIntelliSenseProvider
{
  private readonly bool _isAssembler;

  public NsisIntelliSenseProvider()
    : this(false)
  {
  }

  protected NsisIntelliSenseProvider(bool assembler)
  {
    _isAssembler = assembler;
    FileExtensions = assembler
      ? [NsisProjectBinding.Assembler]
      : [NsisProjectBinding.Script, NsisProjectBinding.Header];
  }

  public string FileExtension => FileExtensions[0];

  public IReadOnlyList<string> FileExtensions { get; }

  private IReadOnlyList<EditorCompletionItem> Instructions =>
    _isAssembler ? NsisInstructions.NslCommands : NsisInstructions.Commands;

  public EditorCompletionList? GetCompletions(EditorIntelliSenseQuery query)
  {
    var (line, column, comments, open) = query;
    if (open && column == line.Length)
      return null;

    foreach (var span in comments)
    {
      var comment = line.AsSpan(span.Start, span.Length);
      var singleLine = _isAssembler
        ? comment.StartsWith("//")
        : comment.StartsWith(";") || comment.StartsWith("#");

      if (column >= span.Start && (column < span.End || (column == span.End && singleLine)))
        return null;
    }

    var start = column;
    var end = column;
    while (start > 0 && IsToken(line[start - 1]))
      start--;

    while (end < line.Length && IsToken(line[end]))
      end++;

    var variable = start < end && line[start] == '$';
    if (!_isAssembler && !variable && !line.AsSpan(0, start).Trim().IsEmpty)
      return null;

    return new EditorCompletionList(
      new EditorLineSpan(start, end - start),
      variable ? NsisInstructions.Variables : Instructions,
      _isAssembler ? StringComparison.Ordinal : StringComparison.OrdinalIgnoreCase);

    static bool IsToken(char c) => char.IsLetterOrDigit(c) || c is '_' or '!' or '#' or '$';
  }
}
