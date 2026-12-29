// Copyright Xeno Innovations, Inc. 2026
// See the LICENSE file in the project root for more information.

namespace Zero.Ide.Extensibility.Dialogs;

public interface IProjectPropertiesPageProvider : IPropertiesPage
{
  string Category { get; }

  ProjectPropertiesContext Context { get; set; }

  bool IsConfigurationSpecific { get; }

  string Title { get; }
}
