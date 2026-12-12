// Copyright Xeno Innovations, Inc. 2026
// See the LICENSE file in the project root for more information.

using System.Windows.Input;
using Dock.Model.Mvvm.Controls;
using Zero.Ide.Extensibility;
using Zero.Ide.ViewModels;

namespace Zero.Ide.Docking;

/// <summary>Welcome Page document.</summary>
/// <param name="shell">Main window shell parent's ViewModel.</param>
/// <param name="page"><see cref="IdeWelcomePage"/>.</param>
internal sealed class WelcomePageDocument(MainWindowViewModel shell, IdeWelcomePage page) : Document
{
  public ICommand NewFile => shell.CmdNew;
  public ICommand OpenFile => shell.CmdOpen;
  public ICommand OpenFolder => shell.CmdOpenFolder;
  public IdeWelcomePage Page { get; } = page;
}
