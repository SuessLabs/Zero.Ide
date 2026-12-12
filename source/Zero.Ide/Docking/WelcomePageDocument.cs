// Copyright Xeno Innovations, Inc. 2026
// See the LICENSE file in the project root for more information.

using System.Windows.Input;
using Dock.Model.Mvvm.Controls;
using Zero.Ide.Extensibility;
using Zero.Ide.ViewModels;

namespace Zero.Ide.Docking;

internal sealed class WelcomePageDocument(MainWindowViewModel shell, IdeWelcomePage page) : Document
{
  public IdeWelcomePage Page { get; } = page;
  public ICommand NewFile => shell.CmdNew;
  public ICommand OpenFile => shell.CmdOpen;
  public ICommand OpenFolder => shell.CmdOpenFolder;
}
