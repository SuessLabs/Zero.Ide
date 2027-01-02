// Copyright Xeno Innovations, Inc. 2026
// See the LICENSE file in the project root for more information.

using Avalonia.Controls;
using Prism.Dialogs;

namespace Zero.Ide.Views.Options;

/// <summary>Hosts the IDE options dialog for Prism.</summary>
public partial class OptionsDialogWindow : Window, IDialogWindow
{
  /// <summary>Initializes the options window.</summary>
  public OptionsDialogWindow()
  {
    InitializeComponent();
  }

  /// <summary>Gets or sets the result returned to the Prism dialog service.</summary>
  public IDialogResult Result { get; set; } = new DialogResult(ButtonResult.Cancel);
}
