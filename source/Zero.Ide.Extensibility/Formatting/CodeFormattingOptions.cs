// Copyright Xeno Innovations, Inc. 2026
// See the LICENSE file in the project root for more information.

using System.IO;
using System.Xml.Linq;

namespace Zero.Ide.Extensibility.Formatting;

/// <summary>Represents formatting settings used to control line width, indentation, line ending style, spacing, and trailing whitespace behavior.</summary>
/// <remarks>Expected ranges are 20-1000 for column width and 1-16 for tab and indent widths. Default values are
/// 100 for column width, 2 for tab width, 2 for indent width, Preserve for line endings, and true for spaces and
/// trim.</remarks>
/// <param name="ColumnWidth">Column guide position. The whitespace formatter leaves long lines intact.</param>
/// <param name="TabWidth">Number of columns represented by a tab character.</param>
/// <param name="IndentWidth">Number of columns used for each indentation level.</param>
/// <param name="LineEndings">Line ending mode to apply. Supported values are Preserve, LF, CRLF, and CR.</param>
/// <param name="Spaces">Indicates whether spaces are used for alignment and formatting.</param>
/// <param name="Trim">Indicates whether trailing whitespace is removed.</param>
public sealed record CodeFormattingOptions(int ColumnWidth, int TabWidth, int IndentWidth, string LineEndings, bool Spaces, bool Trim)
{
  /// <summary>The project element containing the formatting settings.</summary>
  public const string FormattingElement = "Formatting";

  /// <summary>The XML attribute for the editor column guide.</summary>
  public const string ColumnWidthAttribute = "ColumnWidth";
  /// <summary>The XML attribute for tab stop spacing.</summary>
  public const string TabWidthAttribute = "TabWidth";
  /// <summary>The XML attribute for the size of one indentation level.</summary>
  public const string IndentWidthAttribute = "IndentWidth";
  /// <summary>The XML attribute for the line-ending policy.</summary>
  public const string LineEndingsAttribute = "LineEndings";
  /// <summary>The XML attribute that selects spaces for indentation.</summary>
  public const string SpacesAttribute = "Spaces";
  /// <summary>The XML attribute that controls trailing whitespace removal.</summary>
  public const string TrimAttribute = "Trim";

  /// <summary>Default column guide position.</summary>
  public const int DefaultColumnWidth = 100;
  /// <summary>Default number of columns between tab stops.</summary>
  public const int DefaultTabWidth = 2;
  /// <summary>Default number of columns per indentation level.</summary>
  public const int DefaultIndentWidth = 2;
  /// <summary>Default policy for existing line separators.</summary>
  public const string DefaultLineEndingsPreserve = LineEndingsPreserve;

  /// <summary>Use a line feed for each line separator.</summary>
  public const string LineEndingsLF = "LF";
  /// <summary>Use a carriage return followed by a line feed.</summary>
  public const string LineEndingsCRLF = "CRLF";
  /// <summary>Use a carriage return for each line separator.</summary>
  public const string LineEndingsCR = "CR";
  /// <summary>Keep each existing line separator unchanged.</summary>
  public const string LineEndingsPreserve = "Preserve";

  /// <summary>Lowest supported column guide position.</summary>
  public const int ColumnWidthMin = 20;
  /// <summary>Highest supported column guide position.</summary>
  public const int ColumnWidthMax = 1000;

  /// <summary>Minimum supported tab stop spacing in columns.</summary>
  public const int TabWidthMin = 1;
  /// <summary>Maximum supported tab stop spacing in columns.</summary>
  public const int TabWidthMax = 16;

  /// <summary>Minimum indentation level width in columns.</summary>
  public const int IndentWidthMin = 1;
  /// <summary>Maximum indentation level width in columns.</summary>
  public const int IndentWidthMax = 16;

  /// <summary>Reads and validates the formatting settings stored in a project.</summary>
  /// <param name="element">The Formatting element, or null to use all defaults.</param>
  /// <returns>Formatting options with defaults filled in for missing attributes.</returns>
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
