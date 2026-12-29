// Copyright Xeno Innovations, Inc. 2026
// See the LICENSE file in the project root for more information.

using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using Dock.Avalonia.Controls;

namespace Zero.Ide.Docking;

/// <summary>Provides shared layout and pointer behavior for document tabs.</summary>
internal static class DockTabBehavior
{
  private static bool _registered;

  /// <summary>Registers the Welcome Page layout correction and middle-click close handlers once.</summary>
  public static void Register()
  {
    if (_registered)
      return;

    _registered = true;

    Control.LoadedEvent.AddClassHandler<DocumentTabStripItem>((tab, _) =>
    {
      // The first tab can finish measuring after the strip has arranged its scroll viewport.
      if (tab.DataContext is WelcomePageDocument)
        tab.FindAncestorOfType<ScrollViewer>()?
           .FindAncestorOfType<DockPanel>()?
           .InvalidateArrange();
    });

    InputElement.PointerPressedEvent.AddClassHandler<DocumentTabStripItem>((tab, e) =>
    {
      if (e.GetCurrentPoint(tab).Properties.PointerUpdateKind != PointerUpdateKind.MiddleButtonPressed)
        return;

      e.Handled = true;

      if (tab.DataContext is EditorDocument document)
        document.Factory?.CloseDockable(document);
      else if (tab.DataContext is AddinDiffDocument diff)
        diff.Factory?.CloseDockable(diff);
      else if (tab.DataContext is WelcomePageDocument welcome)
        welcome.Factory?.CloseDockable(welcome);
    }, RoutingStrategies.Tunnel);
  }
}
