// Copyright Xeno Innovations, Inc. 2026
// See the LICENSE file in the project root for more information.

using System.Collections.Generic;
using Zero.Ide.Extensibility;

namespace Zero.Ide.Docking;

/// <summary>Exposes tree items and a header for a host-owned add-in tool.</summary>
internal sealed class AddinTreePanel : AddinTextPanel, IIdeTreePanel
{
  private IReadOnlyList<IdeTreeItem> _items = [];

  /// <inheritdoc />
  public IReadOnlyList<IdeTreeItem> Items
  {
    get => _items;
    set => SetProperty(ref _items, value);
  }
}
