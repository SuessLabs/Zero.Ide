// Copyright Xeno Innovations, Inc. 2026
// See the LICENSE file in the project root for more information.

namespace Zero.Ide.Extensibility.Dialogs;

/// <summary>Provides common project context and validation reporting for settings pages.</summary>
public abstract class ProjectPropertiesPage : PropertiesPage, IProjectPropertiesPageProvider
{
  /// <summary>Gets the parent category in the properties tree.</summary>
  public abstract string Category { get; }

  /// <summary>Gets or sets the project draft supplied before visibility is checked.</summary>
  public ProjectPropertiesContext Context { get; set; } = null!;

  /// <summary>Gets whether this page edits one configuration at a time. The default shares settings across configurations.</summary>
  public virtual bool IsConfigurationSpecific => false;

  /// <summary>Gets the page label within its category.</summary>
  public abstract string Title { get; }

  /// <summary>Reports a validation error on the current page.</summary>
  /// <param name="message">The corrective message to show in the properties tab.</param>
  /// <returns>False so the caller can return the result from validation.</returns>
  protected bool Invalid(string message)
  {
    Context.Error = message;
    return false;
  }
}
