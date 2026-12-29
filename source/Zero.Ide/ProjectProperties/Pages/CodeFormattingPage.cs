// Copyright Xeno Innovations, Inc. 2026
// See the LICENSE file in the project root for more information.

using System.Xml.Linq;
using Zero.Ide.Extensibility.Dialogs;
using Zero.Ide.Extensibility.Formatting;

namespace Zero.Ide.ProjectProperties.Pages;

/// <summary>Edits project-wide whitespace and line ending preferences.</summary>
internal sealed class CodeFormattingPage : ProjectFormPage
{
  /// <summary>Gets the parent category in the project properties tree.</summary>
  public override string Category => "Source Code";

  /// <summary>Gets the page title displayed under its category.</summary>
  public override string Title => "Code Formatting";

  /// <summary>Writes formatting attributes to the draft without adding an untouched defaults element.</summary>
  public override void ApplyChanges()
  {
    var changed = false;
    foreach (var field in Fields.Values)
      changed |= field.IsChanged;

    if (Context.Project.Element(CodeFormattingOptions.FormattingElement) is null && !changed)
      return;

    var element = Context.Project.Element(CodeFormattingOptions.FormattingElement)
      ?? new XElement(CodeFormattingOptions.FormattingElement);

    WriteFields(element);
    if (element.Parent is null)
      Context.Project.Add(element);
  }

  /// <summary>Loads the project's formatting options and creates the editable fields.</summary>
  public override void Initialize()
  {
    var style = CodeFormattingOptions.Read(Context.Project.Element(CodeFormattingOptions.FormattingElement));
    Field(CodeFormattingOptions.ColumnWidthAttribute, "Column guide", style.ColumnWidth.ToString());
    Field(CodeFormattingOptions.TabWidthAttribute, "Tab width", style.TabWidth.ToString());
    Field(CodeFormattingOptions.IndentWidthAttribute, "Indent width", style.IndentWidth.ToString());
    Choice(CodeFormattingOptions.LineEndingsAttribute, "Line endings", style.LineEndings,
      CodeFormattingOptions.LineEndingsPreserve, CodeFormattingOptions.LineEndingsLF, CodeFormattingOptions.LineEndingsCRLF, CodeFormattingOptions.LineEndingsCR);
    Switch(CodeFormattingOptions.SpacesAttribute, "Convert indentation tabs to spaces", style.Spaces);
    Switch(CodeFormattingOptions.TrimAttribute, "Remove trailing whitespace", style.Trim);
    Note("Use Edit → Format Document to apply whitespace and line-ending changes.");
  }

  /// <summary>Validates code-formatting option values for column width, tab width, indent width, and line endings.</summary>
  /// <remarks>
  ///   Accepted ranges are 20–1000 for column width and 1–16 for tab and indent widths.
  ///   Accepted line ending values are Preserve, LF, CRLF, and CR.
  /// </remarks>
  /// <returns>
  ///   <see langword="true"/> when all width values are within their allowed ranges and the line ending
  ///   option is valid; otherwise, <see langword="false"/>.
  /// </returns>
  public override bool ValidateChanges()
  {
    foreach (var key in new[]
    {
      CodeFormattingOptions.ColumnWidthAttribute,
      CodeFormattingOptions.TabWidthAttribute,
      CodeFormattingOptions.IndentWidthAttribute,
    })
    {
      if (!int.TryParse(Value(key), out var width) ||
          (key == CodeFormattingOptions.ColumnWidthAttribute
            ? width is < CodeFormattingOptions.ColumnWidthMin or > CodeFormattingOptions.ColumnWidthMax
            : width is < CodeFormattingOptions.TabWidthMin or > CodeFormattingOptions.TabWidthMax))
        return Invalid(
          $"Choose a column width of {CodeFormattingOptions.ColumnWidthMin}–{CodeFormattingOptions.ColumnWidthMax} " +
          $"and tab and indent widths of {CodeFormattingOptions.TabWidthMin}–{CodeFormattingOptions.TabWidthMax}.");
    }

    return Value("LineEndings") is
      CodeFormattingOptions.LineEndingsPreserve or
      CodeFormattingOptions.LineEndingsLF or
      CodeFormattingOptions.LineEndingsCRLF or
      CodeFormattingOptions.LineEndingsCR ||
      Invalid("Use Preserve, LF, CRLF or CR.");
  }
}
