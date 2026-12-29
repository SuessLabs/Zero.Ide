// Copyright Xeno Innovations, Inc. 2026
// See the LICENSE file in the project root for more information.

using Dock.Model.Mvvm.Controls;
using Zero.Ide.Extensibility.Workbench;

namespace Zero.Ide.Docking;

/// <summary>Adapts an SDK text panel to a Dock tool owned by the IDE.</summary>
internal class AddinTextPanel : Tool, IIdeTextPanel
{
  private string _text = string.Empty;

  /// <summary>Gets or sets the text rendered inside the docked panel.</summary>
  public string Text
  {
    get => _text;
    set => SetProperty(ref _text, value);
  }
}
