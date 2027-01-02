// Copyright Xeno Innovations, Inc. 2026
// See the LICENSE file in the project root for more information.

using Avalonia.Controls;

namespace Zero.Ide.Views.Addins;

/// <summary>Displays aligned original and modified lines in a single scrollable document.</summary>
internal partial class AddinDiffView : UserControl
{
  /// <summary>Creates the read-only side-by-side view.</summary>
  public AddinDiffView() => InitializeComponent();
}
