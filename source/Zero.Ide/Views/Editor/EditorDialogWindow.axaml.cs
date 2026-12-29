// Copyright Xeno Innovations, Inc. 2026
// See the LICENSE file in the project root for more information.

using Avalonia.Controls;
using Prism.Dialogs;

namespace Zero.Ide.Views.Editor;

/// <summary>Hosts editor prompts for Prism.</summary>
public partial class EditorDialogWindow : Window, IDialogWindow
{
  /// <summary>Initializes the editor dialog window.</summary>
  public EditorDialogWindow()
  {
    InitializeComponent();
  }

  /// <summary>Gets or sets the result returned to the Prism dialog service.</summary>
  public IDialogResult Result { get; set; } = new DialogResult(ButtonResult.Cancel);
}
