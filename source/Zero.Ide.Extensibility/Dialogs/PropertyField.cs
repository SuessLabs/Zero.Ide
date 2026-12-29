// Copyright Xeno Innovations, Inc. 2026
// See the LICENSE file in the project root for more information.

using System;
using System.ComponentModel;

namespace Zero.Ide.Extensibility.Dialogs;

/// <summary>Exposes an editable string and a Boolean view of the same value for binding.</summary>
/// <param name="initial">The field value when the page was initialized.</param>
/// <param name="changed">Callback invoked when the value changes.</param>
public sealed class PropertyField(string initial, Action changed) : INotifyPropertyChanged
{
  private readonly string _initial = initial;
  private string _value = initial;

  /// <summary>Occurs when the text and checkbox bindings need to refresh.</summary>
  public event PropertyChangedEventHandler? PropertyChanged;

  /// <summary>Gets or sets the field as a Boolean. Unrecognized text reads as false.</summary>
  public bool Checked
  {
    get => bool.TryParse(Value, out var result) && result;
    set => Value = value ? "true" : "false";
  }

  /// <summary>Gets whether the current text differs from the initial value.</summary>
  public bool IsChanged => _initial != _value;

  /// <summary>Gets or sets the field text and notifies the host when it changes.</summary>
  public string Value
  {
    get => _value;
    set
    {
      if (_value == (value ?? ""))
        return;
      _value = value ?? "";
      changed();
      PropertyChanged?.Invoke(this, new(nameof(Value)));
      PropertyChanged?.Invoke(this, new(nameof(Checked)));
    }
  }
}
