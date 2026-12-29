// Copyright Xeno Innovations, Inc. 2026
// See the LICENSE file in the project root for more information.

namespace Zero.Ide.Extensibility.Dialogs;

public abstract class ProjectPropertiesPage : PropertiesPage, IProjectPropertiesPageProvider
{
  public abstract string Category { get; }

  public ProjectPropertiesContext Context { get; set; } = null!;

  public virtual bool IsConfigurationSpecific => false;

  public abstract string Title { get; }

  protected bool Invalid(string message)
  {
    Context.Error = message;
    return false;
  }
}
