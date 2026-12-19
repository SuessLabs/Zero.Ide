// Copyright Xeno Innovations, Inc. 2026
// See the LICENSE file in the project root for more information.

using System;
using System.Runtime.InteropServices;

namespace Zero.Ide.Core.Services;

public class UserProfileService
{
  /// <summary>Known profile versions that are supported for migrations.</summary>
  /// <remarks>
  ///   Versions MUST BE ORDERED from lowest to highest.
  ///   The final entry represents the current profile version.
  ///   Add new entries only for major IDE revisions.
  ///   ONLY use numeric version strings without '+' or '-'.
  /// </remarks>
  internal static string[] ProfileVersions =
  [
    "0.5",
  ];

  private const string PROFILE_ENV_VAR = "ZEROIDE_PROFILE";

  /// <summary>Location for cached data that can be regenerated.</summary>
  public FilePath CacheDir { get; private set; }

  /// <summary>Location for current preferences/settings.</summary>
  public FilePath ConfigDir { get; private set; }

  /// <summary>Gets local user folder (i.e. "%AppData%/Local").</summary>
  ////public FilePath LocalBaseDir { get; private set; }

  /// <summary>Preferences/settings specific to the local machine.</summary>
  public FilePath LocalConfigDir { get; private set; }

  /// <summary>Location for files installed from external sources.</summary>
  public FilePath LocalInstallDir { get; private set; }

  /// <summary>Location for log files.</summary>
  public FilePath LogDir { get; private set; }

  /// <summary>Location for temporary files.</summary>
  /// <remarks>TODO: Clean out temp file at startup.</remarks>
  public FilePath TempDir { get; private set; }

  /// <summary>User-visible root location for user-created data files such as templates, snippets and color schemes.</summary>
  public FilePath UserDataRoot { get; private set; }

  /// <summary>Gets a location by its ID.</summary>
  internal FilePath GetLocation(UserDataKind kind)
  {
    return kind switch
    {
      UserDataKind.LocalInstall => LocalInstallDir,
      UserDataKind.Cache => CacheDir,
      UserDataKind.UserData => UserDataRoot,
      UserDataKind.Logs => LogDir,
      UserDataKind.Config => ConfigDir,
      UserDataKind.LocalConfig => LocalConfigDir,
      UserDataKind.Temp => TempDir,
      _ => throw new ArgumentException("Unknown UserDataLocation:" + kind.ToString()),
    };
  }

  /// <summary>Creates a macOS user profile configuration using the resolved application identifier under the user's Library folder.</summary>
  /// <remarks>Uses paths under ~/Library, including Preferences, Caches, Logs, and Application Support.</remarks>
  /// <param name="version">Product version used to resolve the application identifier.</param>
  /// <returns>A UserProfileService configured with macOS paths for user data, preferences, cache, logs, local install, and temporary files.</returns>
  internal UserProfileService GetMacLayout(string version)
  {
    string appId = GetAppId(version);
    FilePath home = Environment.GetFolderPath(Environment.SpecialFolder.Personal);
    FilePath library = home.Combine("Library");

    FilePath data = library.Combine(appId);
    FilePath preferences = library.Combine("Preferences", appId);
    FilePath cache = library.Combine("Caches", appId);
    FilePath logs = library.Combine("Logs", appId);
    FilePath appSupport = library.Combine("Application Support", appId);

    return new UserProfileService()
    {
      CacheDir = cache,
      UserDataRoot = data,
      ConfigDir = preferences,
      ////LocalBaseDir = LocalBaseDir,
      LocalConfigDir = preferences,
      LogDir = logs,
      LocalInstallDir = appSupport.Combine("LocalInstall"),
      TempDir = cache.Combine("Temp"),
    };
  }

  /// <summary>Gets a <see cref="UserProfileService"/> based on the operating system and the specified profile version.</summary>
  /// <param name="profileVersion">Profile version to load.</param>
  /// <returns>A <see cref="UserProfileService"/> configured for Windows, macOS, or Unix.</returns>
  internal UserProfileService GetProfile(string profileVersion)
  {
    ////var brandedEnvVar = BrandingService.BrandEnvironmentVariable(PROFILE_ENV_VAR);
    ////FilePath testProfileRoot = Environment.GetEnvironmentVariable(brandedEnvVar);
    ////if (!testProfileRoot.IsNullOrEmpty)
    ////  return UserProfileService.ForTest(profileVersion, testProfileRoot);

    if (OperatingSystem.IsWindows())
      return GetWindowsLayout(profileVersion);
    else if (OperatingSystem.IsMacOS())
      return GetMacLayout(profileVersion);
    else
      return GetUnixLayout(profileVersion);
  }

  internal UserProfileService GetUnixLayout(string version)
  {
    FilePath home = Environment.GetFolderPath(Environment.SpecialFolder.Personal);
    FilePath xdgDataHome = new(Environment.GetEnvironmentVariable("XDG_DATA_HOME"));

    if (xdgDataHome.IsNullOrEmpty)
      xdgDataHome = home.Combine(".local", "share");

    FilePath xdgConfigHome = new(Environment.GetEnvironmentVariable("XDG_CONFIG_HOME"));
    if (xdgConfigHome.IsNullOrEmpty)
      xdgConfigHome = home.Combine(".config");

    FilePath xdgCacheHome = new(Environment.GetEnvironmentVariable("XDG_CACHE_HOME"));
    if (xdgCacheHome.IsNullOrEmpty)
      xdgCacheHome = home.Combine(".cache");

    string appId = GetAppId(version);
    FilePath data = xdgDataHome.Combine(appId);
    FilePath config = xdgConfigHome.Combine(appId);
    FilePath cache = xdgCacheHome.Combine(appId);

    return new UserProfileService()
    {
      UserDataRoot = data,
      LocalInstallDir = data.Combine("LocalInstall"),
      ConfigDir = config,
      LocalConfigDir = config,
      CacheDir = cache,
      TempDir = cache.Combine("Temp"),
      LogDir = cache.Combine("Logs"),
    };
  }

  /// <summary>
  ///   Creates a Windows-specific user profile configuration with application data directories
  ///   under roaming and local application data roots.
  /// </summary>
  /// <remarks>Uses the current user's ApplicationData and LocalApplicationData folders as base paths.</remarks>
  /// <param name="version">Version string used to resolve the application identifier for profile directory names.</param>
  /// <returns>
  ///   A UserProfileService populated with user data, configuration, install, log, cache, and
  ///   temporary directory paths for Windows.
  /// </returns>
  internal UserProfileService GetWindowsLayout(string version)
  {
    string appId = GetAppId(version);
    FilePath local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
    FilePath roaming = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);

    // Windows KNOWNFOLDERID GUID for the LocalLow user profile folder (FOLDERID_LocalAppDataLow)
    ////FilePath localLow = GetKnownFolderPath (new Guid ("A520A1A4-1780-4FF6-BD18-167343C5AF16"));

    local = local.Combine(appId);
    roaming = roaming.Combine(appId);

    return new UserProfileService()
    {
      UserDataRoot = roaming,
      ConfigDir = roaming.Combine("Config"),
      ////LocalBaseDir = local, 
      LocalConfigDir = local.Combine("Config"),
      LocalInstallDir = local.Combine("LocalInstall"),
      LogDir = local.Combine("Logs"),
      CacheDir = local.Combine("Cache"),
      TempDir = local.Combine("Temp"),
    };
  }

  /// <summary>Builds the application identifier by combining the profile directory name and version.</summary>
  /// <remarks>Uses the profile directory name when available; otherwise uses the default application name.</remarks>
  /// <param name="version">The version segment to append to the profile directory name.</param>
  /// <returns>A combined identifier string in the form of profile directory name and version.</returns>
  private static string GetAppId(string version)
  {
    string profileDirectoryName = BrandingService.ProfileDirectoryName
      ?? BrandingService.DefaultApplicationName;

    return System.IO.Path.Combine(profileDirectoryName, version);
  }
}
