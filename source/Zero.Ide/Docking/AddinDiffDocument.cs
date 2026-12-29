// Copyright Xeno Innovations, Inc. 2026
// See the LICENSE file in the project root for more information.

using Dock.Model.Mvvm.Controls;
using Zero.Ide.Extensibility.Workbench;

namespace Zero.Ide.Docking;

/// <summary>Represents a read-only add-in comparison in the editor document dock.</summary>
internal sealed class AddinDiffDocument : Document
{
  private IdeDiff _diff = new(string.Empty, string.Empty, []);

  /// <summary>Gets or sets the contents of the comparison.</summary>
  public IdeDiff Diff
  {
    get => _diff;
    set => SetProperty(ref _diff, value);
  }
}
