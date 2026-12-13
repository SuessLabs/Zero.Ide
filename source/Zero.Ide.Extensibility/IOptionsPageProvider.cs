// Copyright Xeno Innovations, Inc. 2026
// See the LICENSE file in the project root for more information.

using System.Collections.Generic;

namespace Zero.Ide.Extensibility;

/// <summary>Contributes a settings page backed by a section of the user profile.</summary>
public interface IOptionsPageProvider
{
  string Key { get; }
  string Title { get; }
  IReadOnlyList<IdeOption> Fields { get; }

  /// <summary>Returns a validation message or null when the draft is valid.</summary>
  string? Validate(IReadOnlyDictionary<string, string> values) => null;
}

/// <summary>Describes a text field or checkbox on an add-in Options page.</summary>
public sealed record IdeOption(string Key, string Label, bool IsCheckBox = false, string? Hint = null, bool IsEnabled = true);
