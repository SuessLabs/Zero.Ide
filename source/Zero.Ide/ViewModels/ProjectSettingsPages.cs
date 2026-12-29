// Copyright Xeno Innovations, Inc. 2026
// See the LICENSE file in the project root for more information.

using System;
using System.IO;
using System.Xml.Linq;
using Avalonia.Controls;
using Avalonia.Data;
using Zero.Ide.Docking;
using Zero.Ide.Extensibility.Dialogs;
using Zero.Ide.Extensibility.Formatting;
using Zero.Ide.Services;

namespace Zero.Ide.ViewModels;

internal sealed class ConfigurationsPage(ProjectPropertiesDocument document) : ProjectPropertiesPage
{
  public override string Category => "Build";
  public override string Title => "Configurations";

  public override void ApplyChanges()
  { }

  public override UserControl CreatePage()
  {
    var name = new TextBox { Watermark = "New configuration name" };
    name.Bind(TextBox.TextProperty, new Binding(nameof(document.NewName)) { Mode = BindingMode.TwoWay });

    var list = new ListBox { ItemsSource = document.Configurations, MaxHeight = 220 };
    list.Bind(ListBox.SelectedItemProperty, new Binding(nameof(document.Configuration)) { Mode = BindingMode.TwoWay });

    return new UserControl
    {
      DataContext = document,
      Content = new StackPanel
      {
        Spacing = 12,
        Children =
        {
          list,
          new Button { Content = "Remove selected", Command = document.RemoveConfiguration },
          name,
          new Button { Content = "Add configuration", Command = document.AddConfiguration },
        },
      },
    };
  }
}

internal sealed class FormattingPage : ProjectFormPage
{
  public override string Category => "Source Code";
  public override string Title => "Code Formatting";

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

internal sealed class PackagePage : ProjectFormPage
{
  public override string Category => "Application";
  public override string Title => "Package";

  public override void ApplyChanges()
  {
    var package = Context.Project.Element("Package") ?? new XElement("Package");
    WriteFields(package);
    if (package.Parent == null && package.HasAttributes)
      Context.Project.Add(package);
  }

  public override void Initialize()
  {
    Note("Project metadata for distribution. Installer resources and compiler directives remain in the source.");
    var package = Context.Project.Element("Package");

    foreach (var key in new[] { "Title", "Version", "Authors", "Description", "Copyright", "ProjectUrl", "Icon" })
    {
      var label = key switch { "ProjectUrl" => "Project URL", "Version" => "Package version", _ => key };
      Field(key, label, (string?)package?.Attribute(key), key == "Description");
    }
  }
}

internal sealed class PackagesPage : ProjectFormPage
{
  public override string Category => "Packages";
  public override string Title => "Dependencies";

  public override void ApplyChanges() => Context.Project.SetElementValue("Dependencies", Value("Dependencies").Length > 0 ? Value("Dependencies") : null);

  public override void Initialize()
  {
    Note("Record third-party libraries and versions used by this project. Entries are informational.");
    Field("Dependencies", "Libraries (one per line)", Context.Project.Element("Dependencies")?.Value, true);
  }
}

internal sealed class RunPropertiesPage : ProjectFormPage
{
  public override string Category => "Build";
  public override bool IsConfigurationSpecific => true;
  public override string Title => "General";
  private bool Installer => Path.GetExtension(Context.ProjectPath).Equals(".nsisproj", StringComparison.OrdinalIgnoreCase);

  public override void ApplyChanges() => WriteFields(Context.Settings);

  public override void Initialize()
  {
    Note("Run without debugging");
    Field("Arguments", "Command-line arguments", (string?)Context.Settings.Attribute("Arguments"));
    Field("WorkingDirectory", "Run in directory", (string?)Context.Settings.Attribute("WorkingDirectory"),
      hint: Installer ? "Installer directory" : "Startup source directory");

    if (!Installer)
      Field("Environment", "Environment variables (one NAME=value per line)", (string?)Context.Settings.Attribute("Environment"), true);
  }

  public override bool ValidateChanges()
  {
    try
    {
      if (!Installer)
        ProjectConfigurations.ParseEnvironment(Value("Environment"));

      return true;
    }
    catch (InvalidDataException ex)
    {
      return Invalid(ex.Message);
    }
  }
}

internal sealed class HeaderPage : ProjectFormPage
{
  public override string Category => "Source Code";
  public override string Title => "Standard Header";

  public override void ApplyChanges() => Context.Project.SetElementValue("StandardHeader", Value("Header").Length == 0 ? null : Value("Header"));

  public override void Initialize()
  {
    Field("Header", "Header for new project source files", Context.Project.Element("StandardHeader")?.Value, true);
    Note("Include comment markers. {FileName} expands to the new file name.");
  }
}
