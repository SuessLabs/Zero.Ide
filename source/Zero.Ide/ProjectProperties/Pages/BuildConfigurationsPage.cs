// Copyright Xeno Innovations, Inc. 2026
// See the LICENSE file in the project root for more information.

using Avalonia.Controls;
using Zero.Ide.Extensibility.Dialogs;
using Zero.Ide.ViewModels.ProjectProperties;
using Zero.Ide.Views.ProjectProperties;

namespace Zero.Ide.ProjectProperties.Pages;

/// <summary>Provides the Build page for adding, selecting and removing named configurations.</summary>
/// <param name="editor">The configuration editor shared with the project tab.</param>
internal sealed class BuildConfigurationsPage(BuildConfigurationsViewModel editor) : ProjectPropertiesPage
{
  /// <summary>Gets the parent category in the project properties tree.</summary>
  public override string Category => "Build";

  /// <summary>Gets the page title displayed under its category.</summary>
  public override string Title => "Configurations";

  /// <summary>Leaves configuration edits in the document draft managed by the bound commands.</summary>
  public override void ApplyChanges()
  {
  }

  /// <summary>Loads the configuration editor layout.</summary>
  /// <returns>The view bound to this project's configuration editor.</returns>
  public override UserControl CreatePage() => new BuildConfigurationsView { DataContext = editor };
}
