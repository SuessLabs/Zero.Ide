// Copyright Xeno Innovations, Inc. 2026
// See the LICENSE file in the project root for more information.

using System;
using System.Collections.Generic;

namespace Zero.Ide.Extensibility.Options;

/// <summary>Describes a text field or checkbox on an add-in Options page.</summary>
/// <param name="Key">Identifier used to store and retrieve the value.</param>
/// <param name="Label">Caption displayed beside the field.</param>
/// <param name="IsCheckBox">True for a Boolean switch, false for a text field.</param>
/// <param name="Hint">Placeholder for an empty text field.</param>
/// <param name="IsEnabled">Whether the user can edit the field.</param>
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
