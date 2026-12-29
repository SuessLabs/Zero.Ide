// Copyright Xeno Innovations, Inc. 2026
// See the LICENSE file in the project root for more information.

using Zero.Ide.Extensibility.Dialogs;

namespace Zero.Ide.ProjectProperties.Pages;

/// <summary>Records the project's informational list of third-party libraries.</summary>
internal sealed class DependenciesPage : ProjectFormPage
{
  /// <summary>Gets the parent category in the project properties tree.</summary>
  public override string Category => "Packages";

  /// <summary>Gets the page title displayed under its category.</summary>
  public override string Title => "Dependencies";

  /// <summary>Updates the Dependencies element or removes it when the list is empty.</summary>
  public override void ApplyChanges() => Context.Project.SetElementValue("Dependencies", Value("Dependencies").Length > 0 ? Value("Dependencies") : null);

  /// <summary>Loads the dependency list into a multiline field.</summary>
  public override void Initialize()
  {
    Note("Record third-party libraries and versions used by this project. Entries are informational.");
    Field("Dependencies", "Libraries (one per line)", Context.Project.Element("Dependencies")?.Value, true);
  }
}
