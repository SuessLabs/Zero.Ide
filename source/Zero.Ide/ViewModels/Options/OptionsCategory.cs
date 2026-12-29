// Copyright Xeno Innovations, Inc. 2026
// See the LICENSE file in the project root for more information.

using System.Collections.Generic;

namespace Zero.Ide.ViewModels.Options;

/// <summary>Maps an Options tree entry to a persistent page view model.</summary>
/// <param name="Key">The stable category identifier.</param>
/// <param name="Title">The label displayed in the tree.</param>
/// <param name="Page">The page shown when this category is selected.</param>
public sealed record OptionsCategory(string Key, string Title, ViewModelBase Page)
{
  /// <summary>Gets the nested categories displayed below this options entry.</summary>
  public IReadOnlyList<OptionsCategory> Children { get; init; } = [];

  /// <summary>Creates a parent whose overview follows its tree entries in order.</summary>
  /// <param name="key">Stable identifier for selecting the parent.</param>
  /// <param name="title">Display name of the parent.</param>
  /// <param name="children">Ordered pages shared by the tree and overview.</param>
  /// <returns>A new parent category with an overview page.</returns>
  internal static OptionsCategory Overview(string key, string title, IReadOnlyList<OptionsCategory> children) =>
    new(key, title, new OptionsOverviewViewModel(children)) { Children = children };
}
