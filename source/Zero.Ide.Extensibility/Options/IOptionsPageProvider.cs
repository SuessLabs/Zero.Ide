// Copyright Xeno Innovations, Inc. 2026
// See the LICENSE file in the project root for more information.

using System.Collections.Generic;

namespace Zero.Ide.Extensibility.Options;

/// <summary>Contributes a settings page backed by a section of the user profile.</summary>
public interface IOptionsPageProvider
{
  /// <summary>Optional introductory text above the fields.</summary>
  string? Description => null;

  /// <summary>Gets the field-related IDE options.</summary>
  IReadOnlyList<IdeOption> Fields { get; }

  /// <summary>Gets the key associated with the current instance.</summary>
  string Key { get; }

  /// <summary>Gets the display order within the parent category, lowest first.</summary>
  int Order => 0;

  /// <summary>Gets a <see cref="ToolsOptionsCategory"/> key, a custom parent title, or null for a top-level page.</summary>
  string? ParentCategory => null;

  /// <summary>Providing a caption enables a button that restores the page's draft defaults.</summary>
  string? ResetCaption => null;

  /// <summary>Gets the title.</summary>
  string Title { get; }

  /// <summary>Returns a validation message or null when the draft is valid.</summary>
  /// <param name="values">Draft field values indexed by option key.</param>
  /// <returns>An error message to display, or null if the settings are valid.</returns>
  string? Validate(IReadOnlyDictionary<string, string> values) => null;
}
