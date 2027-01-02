// Copyright Xeno Innovations, Inc. 2026
// See the LICENSE file in the project root for more information.

namespace Zero.Ide.ViewModels.Options;

/// <summary>Holds the draft code cleanup settings.</summary>
public sealed class CodeCleanupOptionsViewModel : ViewModelBase
{
  private bool _trimTrailingWhitespaceOnSave;

  /// <summary>Gets or sets whether saving removes trailing whitespace.</summary>
  public bool TrimTrailingWhitespaceOnSave
  {
    get => _trimTrailingWhitespaceOnSave;
    set => SetProperty(ref _trimTrailingWhitespaceOnSave, value);
  }
}
