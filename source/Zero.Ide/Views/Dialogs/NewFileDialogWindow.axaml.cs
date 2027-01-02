// Copyright Xeno Innovations, Inc. 2026
// See the LICENSE file in the project root for more information.

using Avalonia.Controls;
using Prism.Dialogs;

namespace Zero.Ide.Views.Dialogs;

/// <summary>Hosts the modal New File dialog.</summary>
public partial class NewFileDialogWindow : Window, IDialogWindow
{
  /// <summary>Loads the centered dialog shell.</summary>
  public NewFileDialogWindow() => InitializeComponent();

  /// <summary>Gets or sets the result returned to the Prism dialog service.</summary>
  public IDialogResult Result { get; set; } = new DialogResult(ButtonResult.Cancel);
}
