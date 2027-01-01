// Copyright 2026-2027 Xeno Innovations, Inc.
// See the LICENSE file in the project root for more information.
// File: ShortcutHint.cs

using Avalonia;
using Avalonia.Controls;

namespace Zero.Ide.Input;

/// <summary>Displays complete chords alongside menu captions while retaining native hints for single gestures.</summary>
public sealed class ShortcutHint : AvaloniaObject
{
  /// <summary>Identifies the shortcut assigned to a menu command.</summary>
  public static readonly AttachedProperty<KeyboardShortcut?> ValueProperty =
    AvaloniaProperty.RegisterAttached<ShortcutHint, MenuItem, KeyboardShortcut?>("Value");

  private static readonly AttachedProperty<string?> CaptionProperty =
      AvaloniaProperty.RegisterAttached<ShortcutHint, MenuItem, string?>("Caption");

  static ShortcutHint()
  {
    ValueProperty.Changed.AddClassHandler<MenuItem>((menu, change) =>
    {
      var shortcut = change.GetNewValue<KeyboardShortcut?>();
      var caption = menu.GetValue(CaptionProperty);
      if (caption == null && menu.Header is string header)
      {
        caption = header;
        menu.SetValue(CaptionProperty, header);
      }

      // Avalonia's native InputGesture accepts only one keystroke.
      menu.InputGesture = shortcut?.Second == null ? shortcut?.First : null;
      if (caption != null)
        menu.Header = shortcut?.Second == null ? caption : $"{caption}    {shortcut}";
    });
  }

  /// <summary>Reads the shortcut shown by a menu item.</summary>
  /// <param name="menu">Menu item displaying the hint.</param>
  public static KeyboardShortcut? GetValue(MenuItem menu) => menu.GetValue(ValueProperty);

  /// <summary>Updates the shortcut shown by a menu item.</summary>
  /// <param name="menu">Menu item displaying the hint.</param>
  /// <param name="value">Assigned shortcut, or null for no assignment.</param>
  public static void SetValue(MenuItem menu, KeyboardShortcut? value) => menu.SetValue(ValueProperty, value);
}
