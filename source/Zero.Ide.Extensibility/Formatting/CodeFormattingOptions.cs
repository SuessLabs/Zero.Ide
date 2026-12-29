// Copyright Xeno Innovations, Inc. 2026
// See the LICENSE file in the project root for more information.

using System.IO;
using System.Xml.Linq;

namespace Zero.Ide.Extensibility.Formatting;

/// <summary>Represents formatting settings used to control line width, indentation, line ending style, spacing, and trailing whitespace behavior.</summary>
/// <remarks>Expected ranges are 20-1000 for column width and 1-16 for tab and indent widths. Default values are
/// 100 for column width, 2 for tab width, 2 for indent width, Preserve for line endings, and true for spaces and
/// trim.</remarks>
/// <param name="ColumnWidth">Maximum line length, in characters.</param>
/// <param name="TabWidth">Number of columns represented by a tab character.</param>
/// <param name="IndentWidth">Number of columns used for each indentation level.</param>
/// <param name="LineEndings">Line ending mode to apply. Supported values are Preserve, LF, CRLF, and CR.</param>
/// <param name="Spaces">Indicates whether spaces are used for alignment and formatting.</param>
/// <param name="Trim">Indicates whether trailing whitespace is removed.</param>
public sealed record CodeFormattingOptions(int ColumnWidth, int TabWidth, int IndentWidth, string LineEndings, bool Spaces, bool Trim)
{
  public const string FormattingElement = "Formatting";

  public const string ColumnWidthAttribute = "ColumnWidth";
  public const string TabWidthAttribute = "TabWidth";
  public const string IndentWidthAttribute = "IndentWidth";
  public const string LineEndingsAttribute = "LineEndings";
  public const string SpacesAttribute = "Spaces";
  public const string TrimAttribute = "Trim";

  public const int DefaultColumnWidth = 100;
  public const int DefaultTabWidth = 2;
  public const int DefaultIndentWidth = 2;
  public const string DefaultLineEndingsPreserve = LineEndingsPreserve;

  public const string LineEndingsLF = "LF";
  public const string LineEndingsCRLF = "CRLF";
  public const string LineEndingsCR = "CR";
  public const string LineEndingsPreserve = "Preserve";

  public const int ColumnWidthMin = 20;
  public const int ColumnWidthMax = 1000;

  public const int TabWidthMin = 1;
  public const int TabWidthMax = 16;

  public const int IndentWidthMin = 1;
  public const int IndentWidthMax = 16;

  public static CodeFormattingOptions Read(XElement? element)
  {
    var options = new CodeFormattingOptions(
      (int?)element?.Attribute(ColumnWidthAttribute) ?? DefaultColumnWidth,
      (int?)element?.Attribute(TabWidthAttribute) ?? DefaultTabWidth,
      (int?)element?.Attribute(IndentWidthAttribute) ?? DefaultIndentWidth,
      (string?)element?.Attribute(LineEndingsAttribute) ?? DefaultLineEndingsPreserve,
      (bool?)element?.Attribute(SpacesAttribute) ?? true,
      (bool?)element?.Attribute(TrimAttribute) ?? true);

    if (options.ColumnWidth is < ColumnWidthMin or > ColumnWidthMax ||
        options.TabWidth is < TabWidthMin or > TabWidthMax ||
        options.IndentWidth is < IndentWidthMin or > IndentWidthMax ||
        options.LineEndings is not (LineEndingsPreserve or LineEndingsLF or LineEndingsCRLF or LineEndingsCR))
    {
      throw new InvalidDataException(
        $"Use a column width of {ColumnWidthMin}–{ColumnWidthMax}, tab and indent widths of {TabWidthMin}–{TabWidthMax}, and Preserve, LF or CRLF.");
    }

    return options;
  }
}
