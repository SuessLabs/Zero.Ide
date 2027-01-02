// Copyright 2026-2027 Xeno Innovations, Inc.
// See the LICENSE file in the project root for more information.
// File: ShortcutRouter.cs

using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Windows.Input;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Zero.Ide.ViewModels;

namespace Zero.Ide.Input;

/// <summary>Routes shortcuts within one window and consumes chord steps before the focused editor processes them.</summary>
internal sealed class ShortcutRouter
{
  private readonly Dictionary<KeyGesture, Dictionary<KeyGesture, ICommand>> _chords = [];
  private readonly List<KeyBinding> _installed = [];
  private readonly MainWindowViewModel _shell;
  private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromMilliseconds(KeyboardShortcuts.ChordTimeoutMs) };
  private readonly Window _window;
  private Key _held;
  private Dictionary<KeyGesture, ICommand>? _pending;

  /// <summary>Attaches routing to a main or floating window for its lifetime.</summary>
  /// <param name="window">Window that receives the keystrokes.</param>
  /// <param name="shell">Command owner and source of current assignments.</param>
  internal ShortcutRouter(Window window, MainWindowViewModel shell)
  {
    _window = window;
    _shell = shell;
    Update();

    _timer.Tick += Cancel;

    window.AddHandler(InputElement.KeyDownEvent, OnKeyDown, RoutingStrategies.Tunnel);
    window.AddHandler(InputElement.KeyUpEvent, OnKeyUp, RoutingStrategies.Tunnel, true);

    window.Deactivated += Cancel;
    window.Closed += (_, _) =>
    {
      Cancel();
      _shell.PropertyChanged -= OnChanged;
    };

    _shell.PropertyChanged += OnChanged;
  }

  /// <summary>Discards the pending step on timeout, loss of activation or a profile change.</summary>
  /// <param name="sender">Window or timeout timer.</param>
  /// <param name="args">Event notification.</param>
  private void Cancel(object? sender = null, EventArgs? args = null)
  {
    _held = Key.None;
    if (_pending == null)
      return;

    _timer.Stop();
    _pending = null;
    _shell.ShowChordPrompt(null);
  }

  /// <summary>Rebuilds the window bindings when the user applies a profile.</summary>
  /// <param name="sender">Shell publishing the settings change.</param>
  /// <param name="args">Name of the changed property.</param>
  private void OnChanged(object? sender, PropertyChangedEventArgs args)
  {
    if (args.PropertyName == nameof(_shell.Shortcuts))
      Update();
  }

  /// <summary>Starts or completes a chord, ignoring modifier changes and repeated key-down notifications.</summary>
  /// <param name="sender">Window receiving the keystroke.</param>
  /// <param name="args">Pressed key and current modifiers.</param>
  private void OnKeyDown(object? sender, KeyEventArgs args)
  {
    if (KeyboardShortcuts.IsModifier(args.Key) || args.Key == Key.None)
      return;

    if (_held == args.Key)
    {
      args.Handled = true;
      return;
    }

    var gesture = new KeyGesture(args.Key, args.KeyModifiers);
    if (_pending is { } continuations)
    {
      args.Handled = true;
      Cancel();
      _held = args.Key;
      if (args.Key != Key.Escape && continuations.TryGetValue(gesture, out var command) && command.CanExecute(null))
        command.Execute(null);

      return;
    }

    if (!_chords.TryGetValue(gesture, out var next))
      return;

    args.Handled = true;

    _held = args.Key;
    _pending = next;
    _shell.ShowChordPrompt(gesture);
    _timer.Start();
  }

  /// <summary>Allows the same key to complete a chord once it has been released.</summary>
  /// <param name="sender">Window receiving the key release.</param>
  /// <param name="args">Released key.</param>
  private void OnKeyUp(object? sender, KeyEventArgs args)
  {
    if (_held == args.Key)
      _held = Key.None;
  }

  /// <summary>Installs ordinary bindings and groups chords by their first combination.</summary>
  private void Update()
  {
    Cancel();
    foreach (var binding in _installed)
      _window.KeyBindings.Remove(binding);

    _installed.Clear();
    _chords.Clear();
    foreach (var command in KeyboardShortcuts.Commands)
    {
      if (_shell.Shortcuts[command.Id] is not { } shortcut)
        continue;

      var action = command.Resolve(_shell);
      if (shortcut.Second is { } second)
      {
        if (!_chords.TryGetValue(shortcut.First, out var continuations))
          _chords.Add(shortcut.First, continuations = []);

        continuations.Add(second, action);
        continue;
      }

      var binding = new KeyBinding { Gesture = shortcut.First, Command = action };
      _installed.Add(binding);
      _window.KeyBindings.Add(binding);
    }
  }
}
