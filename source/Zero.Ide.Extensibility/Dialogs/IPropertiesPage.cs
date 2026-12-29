// Copyright Xeno Innovations, Inc. 2026
// See the LICENSE file in the project root for more information.

using Avalonia.Controls;

namespace Zero.Ide.Extensibility.Dialogs;

/// <summary>Defines the lifecycle of an editable settings page.</summary>
public interface IPropertiesPage
{
  /// <summary>Applies the draft values after all participating pages pass validation.</summary>
  void ApplyChanges();

  /// <summary>Creates the Avalonia content for the page.</summary>
  /// <returns>The control bound to the page's editable values.</returns>
  UserControl CreatePage();

  /// <summary>Loads the draft values before the page is first displayed or validated.</summary>
  void Initialize();

  /// <summary>Checks whether this page applies to the current context.</summary>
  /// <returns>True to include the page in the properties tree.</returns>
  bool IsVisibile();

  /// <summary>Checks draft values before any page applies changes.</summary>
  /// <returns>True to allow saving, or false to stop the save.</returns>
  bool ValidateChanges();
}
