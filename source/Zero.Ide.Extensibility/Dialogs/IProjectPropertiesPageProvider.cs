// Copyright Xeno Innovations, Inc. 2026
// See the LICENSE file in the project root for more information.

namespace Zero.Ide.Extensibility.Dialogs;

/// <summary>Contributes a settings page to a project's properties tab.</summary>
public interface IProjectPropertiesPageProvider : IPropertiesPage
{
  /// <summary>Gets the parent category in the properties tree.</summary>
  string Category { get; }

  /// <summary>Gets or sets the project draft and edit scope supplied by the host.</summary>
  ProjectPropertiesContext Context { get; set; }

  /// <summary>Gets whether the host creates a separate instance for each build configuration.</summary>
  bool IsConfigurationSpecific { get; }

  /// <summary>Gets the page label in the properties tree.</summary>
  string Title { get; }
}
