// Copyright Xeno Innovations, Inc. 2026
// See the LICENSE file in the project root for more information.

using System.Collections.ObjectModel;
using Dock.Model.Mvvm.Controls;
using Zero.Dbg;
using Zero.Ide.Models;

namespace Zero.Ide.ViewModels.Debugging;

/// <summary>Exposes the latest debugger snapshot to the debugger pane.</summary>
public sealed class DebuggerViewModel : Tool
{
  private readonly DebugValueNode _registerScope = new("Registers");
  private string _location = "";
  private string _status = "Start debugging with F5. Toggle a breakpoint with F9 or click the editor gutter.";

  /// <summary>Initializes the debugger display state.</summary>
  public DebuggerViewModel()
  {
    Id = "Debugger";
    Title = "Debugger — Locals";
    CanClose = false;
    CanFloat = true;
    CanPin = false;
    Values.Add(_registerScope);
  }

  /// <summary>Gets the current execution location.</summary>
  public string Location { get => _location; private set => SetProperty(ref _location, value); }

  /// <summary>Gets the displayed processor registers.</summary>
  public ObservableCollection<RegisterValue> Registers { get; } = [];

  /// <summary>Gets the current debugger status text.</summary>
  public string Status { get => _status; private set => SetProperty(ref _status, value); }

  /// <summary>Gets the values available for inspection.</summary>
  public ObservableCollection<DebugValueNode> Values { get; } = [];

  /// <summary>Updates the debugger pane from a session snapshot.</summary>
  /// <param name="snapshot">The latest debugger state.</param>
  public void Update(DebugSnapshot snapshot)
  {
    Status = $"{snapshot.State}: {snapshot.Reason}";

    Location = snapshot.State == DebugState.Paused
      ? $"Thread {snapshot.ThreadId} · EIP 0x{snapshot.InstructionPointer:X8}" +
        (snapshot.Location is { } location ? $" · {location.FilePath}:{location.Line}" : " · Outside mapped ZASM source")
      : "";

    Registers.Clear();
    if (snapshot.Registers is not null)
      foreach (var register in snapshot.Registers)
        Registers.Add(register);

    // Update existing nodes in place so stepping retains selection and expansion.
    var values = snapshot.Registers;
    if (values is null)
    {
      _registerScope.Children.Clear();
      return;
    }

    for (int i = _registerScope.Children.Count - 1; i >= 0; i--)
    {
      var child = _registerScope.Children[i];
      bool present = false;
      foreach (var register in values)
      {
        if (register.Name != child.Name)
          continue;

        present = true;
        break;
      }

      if (!present)
        _registerScope.Children.RemoveAt(i);
    }

    foreach (var register in values)
    {
      DebugValueNode? node = null;
      foreach (var child in _registerScope.Children)
      {
        if (child.Name != register.Name)
          continue;

        node = child;
        break;
      }

      if (node is null)
        _registerScope.Children.Add(new DebugValueNode(register.Name, register.Hex, "uint32"));
      else
        node.Value = register.Hex;
    }
  }
}
