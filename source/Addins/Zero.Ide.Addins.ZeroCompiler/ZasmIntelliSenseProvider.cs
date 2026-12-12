// Copyright Xeno Innovations, Inc. 2026
// See the LICENSE file in the project root for more information.

using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using Zero.Ide.Extensibility;
using Zero.Ide.Models;

namespace Zero.Ide.Addins.ZeroCompiler;

/// <summary>Provides completion and instruction help for Zero Assembly source files.</summary>
public sealed class ZasmIntelliSenseProvider : IEditorIntelliSenseProvider
{
  private const string Label = @"[\p{L}_.][\p{L}\p{Nd}_.]*";

  private static readonly EditorCompletionItem[] Items = CreateItems();

  // The assembler also accepts "name db ..." without a colon.
  private static readonly Regex Statement = new(
    @"^(?>[ \t]*(?:(?<label>" + Label + @")(?:[ \t]*:|(?=[ \t]+db(?:[ \t]|$)))[ \t]*)?)" +
    @"(?<mnemonic>[a-z][a-z0-9]*|$)(?=[ \t]|$)",
    RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

  /// <inheritdoc />
  public string FileExtension => SourceFileExtensions.Assembly;

  /// <inheritdoc />
  public IReadOnlyList<string> FileExtensions { get; } = Array.AsReadOnly(
    new[] { SourceFileExtensions.Assembly, SourceFileExtensions.Header });

  /// <inheritdoc />
  public EditorCompletionList? GetCompletions(EditorIntelliSenseQuery query)
  {
    var (line, column, comments, hasOpenMultilineSpan) = query;
    if (column == line.Length && hasOpenMultilineSpan)
      return null;

    var statement = line.ToCharArray();

    foreach (var span in comments)
    {
      var comment = line.AsSpan(span.Start, span.Length);
      var lineComment = comment.StartsWith(";") || comment.StartsWith("//");
      if (column >= span.Start && (column < span.End || (column == span.End && lineComment)))
        return null;

      // Mask comments without shifting token positions.
      statement.AsSpan(span.Start, span.Length).Fill(' ');
    }

    var sourceLine = new string(statement);
    var match = Statement.Match(sourceLine);
    if (!match.Success)
      return null;

    var mnemonic = match.Groups["mnemonic"];
    var range = new EditorLineSpan(mnemonic.Index, mnemonic.Length);
    if (column >= range.Start && column <= range.End)
      return new EditorCompletionList(range, Items, StringComparison.OrdinalIgnoreCase);

    return !query.IsHover && column > range.End
      ? ZasmOperandCompletion.GetCompletions(query, sourceLine, range.End, mnemonic.Value.ToUpperInvariant())
      : null;
  }

  internal static string? ReadLabel(string line)
  {
    var label = Statement.Match(line).Groups["label"];
    return label.Success ? label.Value : null;
  }

  private static EditorCompletionItem[] CreateItems()
  {
    var items = new EditorCompletionItem[ZasmInstructions.All.Count];
    for (var i = 0; i < items.Length; i++)
    {
      var instruction = ZasmInstructions.All[i];
      items[i] = new EditorCompletionItem(instruction.Text, $"{instruction.Mnemonic} · {instruction.Category}",
      [
        instruction.Summary,
        $"Windows x86  {instruction.WindowsOperands ?? "Unavailable"}",
        $"Linux x64  {instruction.LinuxOperands}",
        instruction.LinuxExample is { } linuxExample
          ? $"Examples  {instruction.Example} (Windows) · {linuxExample} (Linux)"
          : $"Example  {instruction.Example}",
      ]);
    }

    return items;
  }
}
