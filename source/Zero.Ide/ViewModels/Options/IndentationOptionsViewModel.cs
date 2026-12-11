// Copyright Xeno Innovations, Inc. 2026
// See the LICENSE file in the project root for more information.

namespace Zero.Ide.ViewModels.Options;

/// <summary>Holds the draft tabs and indentation settings.</summary>
public sealed class IndentationOptionsViewModel : ViewModelBase
{
  private bool _convertTabsToSpaces;
  private int _indentationSize;

  public bool ConvertTabsToSpaces
  {
    get => _convertTabsToSpaces;
    set => SetProperty(ref _convertTabsToSpaces, value);
  }

  public int IndentationSize
  {
    get => _indentationSize;
    set => SetProperty(ref _indentationSize, value);
  }
}
