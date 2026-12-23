// Copyright Xeno Innovations, Inc. 2026
// See the LICENSE file in the project root for more information.

using System.Windows.Input;

namespace Zero.Ide.Extensibility;

/// <summary>Accesses the current window's commands by case-sensitive ID on the UI thread.</summary>
public interface IIdeCommandService
{
  /// <summary>Checks whether a registered command is currently enabled.</summary>
  bool CanExecute(string id, object? parameter = null);

  /// <summary>Dispatches a command and returns false for missing or disabled commands.</summary>
  bool Execute(string id, object? parameter = null);

  /// <summary>Returns the shared command for binding, or null if unavailable.</summary>
  ICommand? Find(string id);
}
