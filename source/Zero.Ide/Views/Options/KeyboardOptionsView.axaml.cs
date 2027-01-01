// Copyright Xeno Innovations, Inc. 2026
// See the LICENSE file in the project root for more information.

using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Zero.Ide.ViewModels.Options;

namespace Zero.Ide.Views.Options;

/// <summary>Captures a single key combination for the selected command without executing it.</summary>
public partial class KeyboardOptionsView : UserControl
{
  /// <summary>Installs the capture handler before the text box processes editing keys.</summary>
  public KeyboardOptionsView()
  {
    InitializeComponent();
    Capture.AddHandler(KeyDownEvent, OnCapture, RoutingStrategies.Tunnel);
  }

  /// <summary>Leaves dialog traversal intact and waits for a non-modifier key to complete the assignment.</summary>
  /// <param name="sender">Shortcut capture field.</param>
  /// <param name="args">Pressed key and modifiers.</param>
  private void OnCapture(object? sender, KeyEventArgs args)
  {
    if (args.Key is Key.Tab or Key.Escape or Key.Enter)
      return;

    args.Handled = true;
    if (args.Key is Key.LeftCtrl or Key.RightCtrl or Key.LeftShift or Key.RightShift or Key.LeftAlt or Key.RightAlt or Key.LWin or Key.RWin)
      return;

    if (DataContext is KeyboardOptionsViewModel model)
      model.Assign(new KeyGesture(args.Key, args.KeyModifiers));
  }
}
