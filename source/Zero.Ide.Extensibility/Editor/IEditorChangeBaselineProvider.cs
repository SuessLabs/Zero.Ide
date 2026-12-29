// Copyright Xeno Innovations, Inc. 2026
// See the LICENSE file in the project root for more information.

using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace Zero.Ide.Extensibility.Editor;

/// <summary>Supplies the comparison text for editor change markers.</summary>
public interface IEditorChangeBaselineProvider
{
  /// <summary>Gets the Options page key for change tracking, if the provider contributes one.</summary>
  string? OptionsKey => null;

  /// <summary>Returns whether the editor should display change markers.</summary>
  /// <param name="settings">Persisted settings for the provider.</param>
  /// <returns>True when the editor should request a baseline and show change markers.</returns>
  bool IsTrackingEnabled(IReadOnlyDictionary<string, string> settings) => true;

  /// <summary>Reads the text against which the editor compares local changes.</summary>
  /// <param name="filePath">Local path of the file being compared.</param>
  /// <param name="cancellationToken">Cancels the baseline lookup.</param>
  /// <returns>A task yielding the comparison text, or null when no baseline is available.</returns>
  Task<string?> ReadBaselineAsync(string filePath, CancellationToken cancellationToken);

  /// <summary>Subscribes to changes in the file's comparison baseline on the UI thread.</summary>
  /// <param name="filePath">Local path of the file to monitor.</param>
  /// <param name="changed">Callback that requests a fresh baseline.</param>
  /// <returns>A token to dispose when the document disconnects, or null if watching is unavailable.</returns>
  IDisposable? WatchBaseline(string filePath, Action changed) => null;
}
