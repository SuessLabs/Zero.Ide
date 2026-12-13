// Copyright Xeno Innovations, Inc. 2026
// See the LICENSE file in the project root for more information.

namespace Zero.Ide.Core.Services;

public class UserProfileService
{
  private const string PROFILE_ENV_VAR = "ZEROIDE_PROFILE";

  /// <summary>Known profile versions that are supported for migrations.</summary>
  /// <remarks>
  ///   Versions MUST BE ORDERED from lowest to highest.
  ///   The final entry represents the current profile version.
  ///   Add new entries only for major IDE revisions.
  ///   ONLY use numeric version strings without '+' or '-'.
  /// </remarks>
  internal static string[] ProfileVersions =
  [
    "2.4",
    "2.6",
    "2.7",
    "2.8",
    "3.0",
    "4.0",
    "5.0",
    "6.0",
    "7.0"
  ];

  public FilePath
}
