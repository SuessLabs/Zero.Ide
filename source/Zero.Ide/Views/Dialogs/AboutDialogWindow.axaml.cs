// Copyright Xeno Innovations, Inc. 2026
// See the LICENSE file in the project root for more information.

using Avalonia.Controls;
using Prism.Dialogs;

namespace Zero.Ide.Views.Dialogs;

/// <summary>Hosts the About dialog content for Prism.</summary>
public partial class AboutDialogWindow : Window, IDialogWindow
{
  /// <summary>Initializes the About dialog window.</summary>
  public AboutDialogWindow()
  {
    InitializeComponent();
  }

  /// <summary>Gets or sets the result returned to the Prism dialog service.</summary>
  public IDialogResult Result { get; set; } = new DialogResult(ButtonResult.Cancel);
}
