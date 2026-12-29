// Copyright Xeno Innovations, Inc. 2026
// See the LICENSE file in the project root for more information.

using Avalonia.Controls;
using Prism.Dialogs;

namespace Zero.Ide.Views.Dialogs;

/// <summary>Hosts the resizable new project wizard over the main window.</summary>
public partial class NewProjectDialogWindow : Window, IDialogWindow
{
  /// <summary>Loads the modal dialog window.</summary>
  public NewProjectDialogWindow() => InitializeComponent();

  /// <summary>Gets or sets the result returned to the Prism dialog service.</summary>
  public IDialogResult Result { get; set; } = new DialogResult(ButtonResult.Cancel);
}
