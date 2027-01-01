// Copyright Xeno Innovations, Inc. 2026
// See the LICENSE file in the project root for more information.

using System;
using System.Collections.Generic;
using Zero.Ide.Core.Models;

namespace Zero.Ide.Core.Services;

public interface ISettingsService
{
  event EventHandler? SettingsChanged;

  /// <summary>Gets the settings file path.</summary>
  string FilePath { get; }

  /// <summary>Gets IDE-related settings.</summary>
  IdeSettings Ide { get; }

  /// <summary>Gets any load error message.</summary>
  string? LoadError { get; }

  IReadOnlyDictionary<string, string> ReadAddinOptions(string key) => new Dictionary<string, string>();

  void Save(IdeSettings settings);

  void Save(IdeSettings settings, IReadOnlyDictionary<string, IReadOnlyDictionary<string, string>> addinOptions) =>
    Save(settings);
}
