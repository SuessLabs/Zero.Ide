// Copyright Xeno Innovations, Inc. 2026
// See the LICENSE file in the project root for more information.

using System;
using System.Collections.Generic;

namespace Zero.Ide.Models;

public static class BuildConstants
{
  public const string DebugConfiguration = "Debug";
  public const string ReleaseConfiguration = "Release";
  public const string WindowsExecutableExtension = ".exe";

  public static IReadOnlyList<string> Configurations { get; } =
    Array.AsReadOnly<string>([DebugConfiguration, ReleaseConfiguration]);

  public static bool IsSupportedConfiguration(string configuration) =>
    configuration is DebugConfiguration or ReleaseConfiguration;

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
