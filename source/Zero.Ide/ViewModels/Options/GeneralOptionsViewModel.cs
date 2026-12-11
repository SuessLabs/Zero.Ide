// Copyright Xeno Innovations, Inc. 2026
// See the LICENSE file in the project root for more information.

namespace Zero.Ide.ViewModels.Options;

/// <summary>Holds the draft update preferences for Environment > General.</summary>
public sealed class GeneralOptionsViewModel : ViewModelBase
{
  private bool _checkForUpdatesOnStartup;
  private bool _includePrereleaseUpdates;

  public bool CheckForUpdatesOnStartup
  {
    get => _checkForUpdatesOnStartup;
    set => SetProperty(ref _checkForUpdatesOnStartup, value);
  }

  public bool IncludePrereleaseUpdates
  {
    get => _includePrereleaseUpdates;
    set => SetProperty(ref _includePrereleaseUpdates, value);
  }
}
