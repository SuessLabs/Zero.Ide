// Copyright Xeno Innovations, Inc. 2026
// See the LICENSE file in the project root for more information.

using System;
using System.ComponentModel;

namespace Zero.Ide.Extensibility.Dialogs;

public sealed class PropertyField(string initial, Action changed) : INotifyPropertyChanged
{
  private readonly string _initial = initial;
  private string _value = initial;

  public event PropertyChangedEventHandler? PropertyChanged;

  public bool Checked
  {
    get => bool.TryParse(Value, out var result) && result;
    set => Value = value ? "true" : "false";
  }

  public bool IsChanged => _initial != _value;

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
