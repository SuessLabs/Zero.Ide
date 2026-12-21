// Copyright Xeno Innovations, Inc. 2026
// See the LICENSE file in the project root for more information.

using System;
using System.Collections.Generic;

namespace Zero.Ide.Extensibility;

/// <summary>Contributes a settings page backed by a section of the user profile.</summary>
public interface IOptionsPageProvider
{
  IReadOnlyList<IdeOption> Fields { get; }

  string Key { get; }

  /// <summary>Gets the display order within the parent category, lowest first.</summary>
  int Order => 0;

  /// <summary>Gets an existing category key or label, a new parent label, or null for a top-level page.</summary>
  string? ParentCategory => null;

  string Title { get; }

  /// <summary>Returns a validation message or null when the draft is valid.</summary>
  string? Validate(IReadOnlyDictionary<string, string> values) => null;
}

/// <summary>Describes a text field or checkbox on an add-in Options page.</summary>
public sealed record IdeOption(string Key, string Label, bool IsCheckBox = false, string? Hint = null, bool IsEnabled = true)
{
  public bool BrowseFolder { get; init; }
  /// <summary>Gets the file picker patterns, or null to omit file selection.</summary>
  public IReadOnlyList<string>? FilePatterns { get; init; }

  /// <summary>Gets the initial value shown for an empty setting.</summary>
  public string DefaultValue { get; init; } = string.Empty;

  public Uri? DownloadUri { get; init; }
}
