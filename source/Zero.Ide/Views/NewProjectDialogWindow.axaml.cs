// Copyright Xeno Innovations, Inc. 2026
// See the LICENSE file in the project root for more information.

using Avalonia.Controls;
using Prism.Dialogs;

namespace Zero.Ide.Views;

/// <summary>Hosts the resizable new project wizard over the main window.</summary>
public partial class NewProjectDialogWindow : Window, IDialogWindow
{
  /// <summary>Loads the modal dialog window.</summary>
  public NewProjectDialogWindow() => InitializeComponent();

  public IDialogResult Result { get; set; } = new DialogResult(ButtonResult.Cancel);
}
