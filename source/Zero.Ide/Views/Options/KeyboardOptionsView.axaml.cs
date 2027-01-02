// Copyright 2026-2027 Xeno Innovations, Inc.
// See the LICENSE file in the project root for more information.
// File: KeyboardOptionsView.axaml.cs

using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Zero.Ide.Input;
using Zero.Ide.ViewModels.Options;

namespace Zero.Ide.Views.Options;

/// <summary>Records one or two keystrokes for the selected command without executing them.</summary>
public partial class KeyboardOptionsView : UserControl
{
  private Key _held;

  /// <summary>Installs the capture handler before the text box processes editing keys.</summary>
  public KeyboardOptionsView()
  {
    InitializeComponent();
    Capture.AddHandler(KeyDownEvent, OnCapture, RoutingStrategies.Tunnel);

    Capture.AddHandler(KeyUpEvent, (_, args) =>
    {
      if (args.Key == _held)
        _held = Key.None;
    }, RoutingStrategies.Tunnel, true);

    Capture.LostFocus += (_, _) =>
    {
      (DataContext as KeyboardOptionsViewModel)?.EndCapture();
      _held = Key.None;
    };
  }

  /// <summary>Records a single gesture immediately and appends a second step during the chord interval.</summary>
  /// <param name="sender">Shortcut capture field.</param>
  /// <param name="args">Pressed key and modifiers.</param>
  private void OnCapture(object? sender, KeyEventArgs args)
  {
    if (args.Key is Key.Tab or Key.Escape or Key.Enter)
      return;

    args.Handled = true;
    if (KeyboardShortcuts.IsModifier(args.Key) || args.Key == _held ||
        DataContext is not KeyboardOptionsViewModel model)
      return;

    _held = args.Key;
    model.Capture(new KeyGesture(args.Key, args.KeyModifiers));
  }
}
