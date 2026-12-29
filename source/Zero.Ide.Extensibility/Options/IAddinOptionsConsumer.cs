// Copyright Xeno Innovations, Inc. 2026
// See the LICENSE file in the project root for more information.

using System.Collections.Generic;

namespace Zero.Ide.Extensibility.Options;

/// <summary>Receives persisted options when a status bar item loads or settings change.</summary>
public interface IAddinOptionsConsumer
{
  /// <summary>Gets the key that identifies the options.</summary>
  string OptionsKey { get; }

  /// <summary>Applies configuration options from a read-only collection of key/value pairs.</summary>
  /// <param name="values">A read-only dictionary of option names and their corresponding values.</param>
  void ApplyOptions(IReadOnlyDictionary<string, string> values);
}
