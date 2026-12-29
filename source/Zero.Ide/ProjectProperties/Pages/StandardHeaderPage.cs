// Copyright Xeno Innovations, Inc. 2026
// See the LICENSE file in the project root for more information.

using Zero.Ide.Extensibility.Dialogs;

namespace Zero.Ide.ProjectProperties.Pages;

/// <summary>Edits the comment header inserted into newly created source files.</summary>
internal sealed class StandardHeaderPage : ProjectFormPage
{
  /// <summary>Gets the parent category in the project properties tree.</summary>
  public override string Category => "Source Code";

  /// <summary>Gets the page title displayed under its category.</summary>
  public override string Title => "Standard Header";

  /// <summary>Updates the StandardHeader element or removes it when cleared.</summary>
  public override void ApplyChanges() => Context.Project.SetElementValue("StandardHeader", Value("Header").Length == 0 ? null : Value("Header"));

  /// <summary>Loads the header template and explains the file name placeholder.</summary>
  public override void Initialize()
  {
    Field("Header", "Header for new project source files", Context.Project.Element("StandardHeader")?.Value, true);
    Note("Include comment markers. {FileName} expands to the new file name.");
  }
}
