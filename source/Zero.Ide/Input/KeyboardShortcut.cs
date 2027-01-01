// Copyright 2026-2027 Xeno Innovations, Inc.
// See the LICENSE file in the project root for more information.
// File: KeyboardShortcut.cs

using Avalonia.Input;

namespace Zero.Ide.Input;

/// <summary>Represents a single keyboard gesture or an ordered two-step chord.</summary>
/// <param name="First">Gesture that executes a single shortcut or starts a chord.</param>
/// <param name="Second">Gesture required to complete the chord, or null for a single shortcut.</param>
public sealed record KeyboardShortcut(KeyGesture First, KeyGesture? Second = null)
{
  /// <summary>Wraps an existing single-key assignment without changing its gesture.</summary>
  /// <param name="gesture">Original Avalonia gesture.</param>
  public static implicit operator KeyboardShortcut(KeyGesture gesture) => new(gesture);

  /// <summary>Formats the shortcut for menus, the recorder and INI storage.</summary>
  /// <returns>One gesture or two gestures separated by a comma and a space.</returns>
  public override string ToString() => Second == null ? First.ToString() : $"{First}, {Second}";
}
