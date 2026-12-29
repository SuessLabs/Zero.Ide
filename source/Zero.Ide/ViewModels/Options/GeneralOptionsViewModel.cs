// Copyright Xeno Innovations, Inc. 2026
// See the LICENSE file in the project root for more information.

namespace Zero.Ide.ViewModels.Options;

/// <summary>Holds the draft update preferences for Environment > General.</summary>
public sealed class GeneralOptionsViewModel : ViewModelBase
{
  private bool _checkForUpdatesOnStartup;
  private bool _includePrereleaseUpdates;

  /// <summary>Gets or sets whether the IDE checks for updates at startup.</summary>
  public bool CheckForUpdatesOnStartup
  {
    get => _checkForUpdatesOnStartup;
    set => SetProperty(ref _checkForUpdatesOnStartup, value);
  }

  /// <summary>Gets or sets whether update checks include prereleases.</summary>
  public bool IncludePrereleaseUpdates
  {
    get => _includePrereleaseUpdates;
    set => SetProperty(ref _includePrereleaseUpdates, value);
  }
}
