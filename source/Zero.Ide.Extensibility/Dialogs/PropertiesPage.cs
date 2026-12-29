// Copyright Xeno Innovations, Inc. 2026
// See the LICENSE file in the project root for more information.

using Avalonia.Controls;

namespace Zero.Ide.Extensibility.Dialogs;

/// <summary>Provides default visibility, initialization, and validation for an editable settings page.</summary>
public abstract class PropertiesPage : IPropertiesPage
{
  /// <summary>Copies validated settings into the host's draft.</summary>
  public abstract void ApplyChanges();

  /// <summary>Builds the page's visual content.</summary>
  /// <returns>The Avalonia control to display for this page.</returns>
  public abstract UserControl CreatePage();

  /// <summary>Loads initial settings. Override to prepare the model before validation or display.</summary>
  public virtual void Initialize()
  {
  }

  /// <summary>Checks whether the host should display this page.</summary>
  /// <returns>True by default. Override to filter by context.</returns>
  public virtual bool IsVisibile() => true;

  /// <summary>Checks whether the edited settings may be applied.</summary>
  /// <returns>True by default. Return false to prevent saving invalid settings.</returns>
  public virtual bool ValidateChanges() => true;
}
