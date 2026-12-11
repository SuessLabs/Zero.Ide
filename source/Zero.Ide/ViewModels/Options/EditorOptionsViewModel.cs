// Copyright Xeno Innovations, Inc. 2026
// See the LICENSE file in the project root for more information.

namespace Zero.Ide.ViewModels.Options;

/// <summary>Provides the same editor option drafts to the overview and its three detail pages.</summary>
public sealed class EditorOptionsViewModel : ViewModelBase
{
  public AppearanceOptionsViewModel Appearance { get; } = new();
  public CodeCleanupOptionsViewModel CodeCleanup { get; } = new();
  public IndentationOptionsViewModel Indentation { get; } = new();
}
