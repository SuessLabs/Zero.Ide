// Copyright 2026-2027 Xeno Innovations, Inc.
// See the LICENSE file in the project root for more information.
// File: KeyboardOptionsViewModel.cs

using System;
using System.Collections.Generic;
using Avalonia.Input;
using Prism.Commands;
using Zero.Ide.Core.Models;
using Zero.Ide.Input;

namespace Zero.Ide.ViewModels.Options;

/// <summary>Edits separate shortcut assignments for the two built-in keyboard profiles before Apply or OK.</summary>
public sealed class KeyboardOptionsViewModel : ViewModelBase
{
  private readonly List<ShortcutRow>[] _profiles = [[], []];

  private KeyGesture? _first;
  private int _profile;
  private ShortcutRow? _selected;
  private long _started;

  /// <summary>Initializes profile defaults and commands for clearing and resetting assignments.</summary>
  public KeyboardOptionsViewModel()
  {
    CmdClear = new DelegateCommand(() => Assign(null));
    CmdReset = new DelegateCommand(() =>
    {
      EndCapture();
      foreach (var row in Rows)
        row.Gesture = row.Default;
    });
    Load(IdeSettings.Default);
  }

  /// <summary>Gets the command that unbinds the selected action.</summary>
  public DelegateCommand CmdClear { get; }

  /// <summary>Gets the command that restores the current profile's defaults.</summary>
  public DelegateCommand CmdReset { get; }

  /// <summary>Gets or sets the active keyboard profile index.</summary>
  public int Profile
  {
    get => _profile;
    set
    {
      if (value is 0 or 1 && SetProperty(ref _profile, value))
      {
        RaisePropertyChanged(nameof(Rows));
        Selected = Rows[0];
      }
    }
  }

  /// <summary>Gets the available keyboard profile names.</summary>
  public IReadOnlyList<string> Profiles { get; } = ["Zero IDE", "Visual Studio Based"];

  /// <summary>Gets the current profile's command list.</summary>
  public IReadOnlyList<ShortcutRow> Rows => _profiles[Profile];

  /// <summary>Gets or sets the command receiving the next captured key.</summary>
  public ShortcutRow? Selected
  {
    get => _selected;
    set
    {
      if (SetProperty(ref _selected, value))
        EndCapture();
    }
  }

  /// <summary>Changes the selected draft assignment without publishing it to running editor windows.</summary>
  /// <param name="gesture">Captured combination, or null to unbind.</param>
  internal void Assign(KeyboardShortcut? gesture)
  {
    EndCapture();
    Selected?.Gesture = gesture;
  }

  /// <summary>Records a single gesture immediately or completes a chord while the first step is pending.</summary>
  /// <param name="gesture">New key combination recorded for the selected command.</param>
  internal void Capture(KeyGesture gesture)
  {
    if (Selected == null)
      return;

    if (_first != null && Environment.TickCount64 - _started < KeyboardShortcuts.ChordTimeoutMs)
      Assign(new KeyboardShortcut(_first, gesture));
    else
    {
      Assign(new KeyboardShortcut(gesture));
      _first = gesture;
      _started = Environment.TickCount64;
    }
  }

  /// <summary>Validates the profile and saves only assignments that differ from its defaults.</summary>
  /// <param name="index">Profile index in the order displayed in Options.</param>
  internal string Encode(int index)
  {
    EndCapture();
    var map = new Dictionary<string, KeyboardShortcut?>();
    var edits = new List<string>();
    foreach (var row in _profiles[index])
    {
      var gesture = row.Gesture;
      if (gesture != row.Default)
      {
        if (gesture != null)
          KeyboardShortcuts.Parse(gesture.ToString());

        edits.Add($"{row.Id}={gesture}");
      }

      map.Add(row.Id, gesture);
    }

    KeyboardShortcuts.Validate(map);
    return string.Join(';', edits);
  }

  /// <summary>Finishes a single-step assignment when focus moves or settings are applied.</summary>
  internal void EndCapture() => _first = null;

  /// <summary>Rebuilds both drafts from persisted settings.</summary>
  /// <param name="settings">Saved keyboard preferences.</param>
  internal void Load(IdeSettings settings)
  {
    for (var i = 0; i < _profiles.Length; i++)
    {
      var profile = KeyboardShortcuts.Read(settings, i == 1);
      _profiles[i].Clear();
      foreach (var command in KeyboardShortcuts.Commands)
      {
        var preset = i == 1 ? command.VisualStudio ?? command.Default : command.Default;
        _profiles[i].Add(new ShortcutRow(command.Id, command.Title, preset) { Gesture = profile[command.Id] });
      }
    }

    Profile = settings.VisualStudioKeyboard ? 1 : 0;
    RaisePropertyChanged(nameof(Rows));
    Selected = Rows[0];
  }
}

/// <summary>Holds a command assignment while the Keyboard page is open.</summary>
/// <param name="id">Stable settings key.</param>
/// <param name="title">Human-readable command title.</param>
/// <param name="preset">Original shortcut for the selected profile.</param>
/// <remarks>It's only used here, can keep it in this file.</remarks>
public sealed class ShortcutRow(string id, string title, KeyboardShortcut preset) : ViewModelBase
{
  private KeyboardShortcut? _gesture;

  /// <summary>Gets or sets the pending key combination.</summary>
  public KeyboardShortcut? Gesture { get => _gesture; internal set => SetProperty(ref _gesture, value); }

  /// <summary>Gets the name displayed beside the assignment.</summary>
  public string Title => title;

  /// <summary>Gets the current profile's default gesture.</summary>
  internal KeyboardShortcut Default => preset;

  /// <summary>Gets the INI command key.</summary>
  internal string Id => id;
}
