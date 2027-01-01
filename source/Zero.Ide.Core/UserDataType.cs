// Copyright Xeno Innovations, Inc. 2026
// See the LICENSE file in the project root for more information.

namespace Zero.Ide.Core;

/// <summary>Identifies the user profile directory that the IDE should use for a given kind of data.</summary>
public enum UserDataKind
{
  /// <summary>Cached data that the IDE can regenerate.</summary>
  Cache,

  /// <summary>Preferences and settings for the current user profile.</summary>
  Config,

  /// <summary>Settings specific to the current machine, such as local tool paths.</summary>
  LocalConfig,

  /// <summary>User-created files such as templates, snippets and color schemes.</summary>
  UserData,

  /// <summary>Log files written by the IDE.</summary>
  Logs,

  /// <summary>Files installed from external sources for the current user.</summary>
  LocalInstall,

  /// <summary>Temporary files created during IDE operations.</summary>
  Temp,
}
