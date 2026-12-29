// Copyright Xeno Innovations, Inc. 2026
// See the LICENSE file in the project root for more information.

using System.Windows.Input;

namespace Zero.Ide.Extensibility.Commands;

/// <summary>Accesses the current window's commands by case-sensitive ID on the UI thread.</summary>
public interface IIdeCommandService
{
  /// <summary>Checks whether a registered command is currently enabled.</summary>
  /// <param name="id">Case-sensitive identifier of the command.</param>
  /// <param name="parameter">Optional value to pass to the command's availability check.</param>
  /// <returns>True if the command exists and can run with the supplied parameter.</returns>
  bool CanExecute(string id, object? parameter = null);

  /// <summary>Dispatches a command and returns false for missing or disabled commands.</summary>
  /// <param name="id">Case-sensitive identifier of the command.</param>
  /// <param name="parameter">Optional value passed to the command.</param>
  /// <returns>True if the command was dispatched, or false if it was missing or disabled.</returns>
  bool Execute(string id, object? parameter = null);

  /// <summary>Returns the shared command for binding, or null if unavailable.</summary>
  /// <param name="id">Case-sensitive identifier of the command.</param>
  /// <returns>The command for UI binding, or null if it is unavailable.</returns>
  ICommand? Find(string id);
}
