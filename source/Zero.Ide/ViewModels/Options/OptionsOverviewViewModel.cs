// Copyright Xeno Innovations, Inc. 2026
// See the LICENSE file in the project root for more information.

using System.Collections.Generic;

namespace Zero.Ide.ViewModels.Options;

/// <summary>Shares the tree's ordered child pages and their live drafts with a category overview.</summary>
/// <param name="sections">Child categories displayed in the Options tree.</param>
public sealed class OptionsOverviewViewModel(IReadOnlyList<OptionsCategory> sections) : ViewModelBase
{
  /// <summary>Gets the sections available from the options overview.</summary>
  public IReadOnlyList<OptionsCategory> Sections { get; } = sections;
}
