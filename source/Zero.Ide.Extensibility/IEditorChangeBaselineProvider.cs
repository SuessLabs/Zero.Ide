// Copyright Xeno Innovations, Inc. 2026
// See the LICENSE file in the project root for more information.

using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace Zero.Ide.Extensibility;

/// <summary>Supplies the comparison text for editor change markers.</summary>
public interface IEditorChangeBaselineProvider
{
  /// <summary>Gets the Options page key for change tracking, if the provider contributes one.</summary>
  string? OptionsKey => null;

  /// <summary>Returns whether the editor should display change markers.</summary>
  bool IsTrackingEnabled(IReadOnlyDictionary<string, string> settings) => true;

  /// <summary>Returns the baseline, or null when the provider does not track this local file.</summary>
  Task<string?> ReadBaselineAsync(string filePath, CancellationToken cancellationToken);

  /// <summary>Subscribes to changes in the file's comparison baseline on the UI thread.</summary>
  /// <returns>A token to dispose when the document disconnects, or null if watching is unavailable.</returns>
  IDisposable? WatchBaseline(string filePath, Action changed) => null;
}
