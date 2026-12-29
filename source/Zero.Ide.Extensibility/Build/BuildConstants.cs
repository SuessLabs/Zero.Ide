// Copyright Xeno Innovations, Inc. 2026
// See the LICENSE file in the project root for more information.

using System;
using System.Collections.Generic;

namespace Zero.Ide.Extensibility.Build;

/// <summary>Provides built-in build configuration names and validation for artifact names.</summary>
/// <summary>Provides built-in build configuration names and validation for artifact names.</summary>
public static class BuildConstants
{
  /// <summary>The built-in configuration used for standalone debugging.</summary>
  public const string DebugConfiguration = "Debug";

  /// <summary>The built-in release configuration.</summary>
  public const string ReleaseConfiguration = "Release";

  /// <summary>The filename suffix for Windows executable output.</summary>
  public const string WindowsExecutableExtension = ".exe";

  /// <summary>Gets the built-in configuration names in toolbar order.</summary>
  public static IReadOnlyList<string> Configurations { get; } =
    Array.AsReadOnly<string>([DebugConfiguration, ReleaseConfiguration]);

  /// <summary>Checks whether a name identifies a built-in configuration.</summary>
  /// <param name="configuration">The case-sensitive configuration name.</param>
  /// <returns>True for Debug or Release. Custom names return false.</returns>
  public static bool IsSupportedConfiguration(string configuration) =>
    configuration is DebugConfiguration or ReleaseConfiguration;

  /// <summary>Checks whether a configuration or output name is a portable path component.</summary>
  /// <param name="name">The proposed name without any directory or extension.</param>
  /// <returns>True for a nonreserved name of up to 64 ASCII letters, digits, underscores, or hyphens starting with a letter or digit.</returns>
  public static bool IsValidName(string name)
  {
    if (string.IsNullOrWhiteSpace(name) || name.Length > 64 || !char.IsAsciiLetterOrDigit(name[0]))
      return false;

    foreach (var character in name)
      if (!char.IsAsciiLetterOrDigit(character) && character is not ('-' or '_'))
        return false;

    var upper = name.ToUpperInvariant();
    return upper is not ("CON" or "PRN" or "AUX" or "NUL") &&
      !(upper.Length == 4 && (upper.StartsWith("COM", StringComparison.Ordinal) || upper.StartsWith("LPT", StringComparison.Ordinal)) && char.IsAsciiDigit(upper[3]));
  }
}
