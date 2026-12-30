// Copyright Xeno Innovations, Inc. 2026
// See the LICENSE file in the project root for more information.

using System;
using Avalonia;
using Avalonia.Controls;

namespace Zero.Ide.Docking;

/// <summary>Restores native top-edge resizing where the floating dock's drag grip covers the Windows frame.</summary>
internal static class FloatingWindowResize
{
  private const uint WmNcHitTest = 0x0084;
  private const int HtTop = 12;
  private const int HtTopLeft = 13;
  private const int HtTopRight = 14;
  private const int ResizeBorder = 6;
  private const int CornerWidth = 8;

  /// <summary>Lets Windows handle resize cursors and dragging at the top of a floating host.</summary>
  /// <param name="window">The floating host that owns the native message hook.</param>
  internal static void Attach(Window window)
  {
    if (!OperatingSystem.IsWindows())
      return;

    Win32Properties.AddWndProcHookCallback(window, (nint hwnd, uint message, nint wParam, nint lParam, ref bool handled) =>
    {
      if (handled || message != WmNcHitTest || !window.IsExtendedIntoWindowDecorations)
        return 0;

      // WM_NCHITTEST uses signed screen pixels, including negative coordinates on secondary monitors.
      var screen = new PixelPoint(unchecked((short)lParam), unchecked((short)(lParam >> 16)));
      var hit = HitTest(window.PointToClient(screen), window.ClientSize, window.WindowState, window.CanResize);
      handled = hit != 0;
      return hit;
    });
  }

  /// <summary>Identifies the top border and corners in device-independent client coordinates.</summary>
  /// <param name="point">Pointer position relative to the client origin.</param>
  /// <param name="size">Client size of the floating window.</param>
  /// <param name="state">Current window state.</param>
  /// <param name="canResize">Whether the host allows resizing.</param>
  /// <returns>The native sizing hit code, or zero to leave normal input handling unchanged.</returns>
  internal static int HitTest(Point point, Size size, WindowState state, bool canResize)
  {
    if (!canResize || state != WindowState.Normal || point.Y < 0 || point.Y >= ResizeBorder ||
        point.X < 0 || point.X >= size.Width || point.Y >= size.Height)
      return 0;

    if (point.X < CornerWidth)
      return HtTopLeft;

    return point.X >= size.Width - CornerWidth ? HtTopRight : HtTop;
  }
}
