// Copyright Xeno Innovations, Inc. 2026
// See the LICENSE file in the project root for more information.

namespace Zero.Ide.ViewModels.Options;

/// <summary>Provides the same editor option drafts to the overview and its three detail pages.</summary>
public sealed class EditorOptionsViewModel : ViewModelBase
{
  /// <summary>Gets the editor appearance preferences.</summary>
  public AppearanceOptionsViewModel Appearance { get; } = new();

  /// <summary>Gets the cleanup rules applied to source text.</summary>
  public CodeCleanupOptionsViewModel CodeCleanup { get; } = new();

  /// <summary>Gets the editor indentation preferences.</summary>
  public IndentationOptionsViewModel Indentation { get; } = new();
}
