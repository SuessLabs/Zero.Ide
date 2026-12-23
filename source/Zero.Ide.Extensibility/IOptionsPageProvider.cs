// Copyright Xeno Innovations, Inc. 2026
// See the LICENSE file in the project root for more information.

using System;
using System.Collections.Generic;

namespace Zero.Ide.Extensibility;

/// <summary>Receives persisted options when a status bar item loads or settings change.</summary>
public interface IAddinOptionsConsumer
{
  /// <summary>Gets the key that identifies the options.</summary>
  string OptionsKey { get; }

  /// <summary>Applies configuration options from a read-only collection of key/value pairs.</summary>
  /// <param name="values">A read-only dictionary of option names and their corresponding values.</param>
  void ApplyOptions(IReadOnlyDictionary<string, string> values);
}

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
  string? Validate(IReadOnlyDictionary<string, string> values) => null;
}

/// <summary>Describes a text field or checkbox on an add-in Options page.</summary>
public sealed record IdeOption(string Key, string Label, bool IsCheckBox = false, string? Hint = null, bool IsEnabled = true)
{
  /// <summary>Gets a value indicating whether folder browsing is enabled.</summary>
  /// <remarks>Can only be set during object initialization.</remarks>
  public bool BrowseFolder { get; init; }

  /// <summary>Gets the file picker patterns, or null to omit file selection.</summary>
  public IReadOnlyList<string>? FilePatterns { get; init; }

  /// <summary>Gets the initial value shown for an empty setting.</summary>
  public string DefaultValue { get; init; } = string.Empty;

  /// <summary>Gets the URI for downloading the resource.</summary>
  public Uri? DownloadUri { get; init; }
}
