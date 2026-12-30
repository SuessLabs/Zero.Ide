// Copyright Xeno Innovations, Inc. 2026
// See the LICENSE file in the project root for more information.

using Avalonia.Input;

namespace Zero.Ide.Input;

/// <summary>Editor Keyboard shortcuts.</summary>
/// <remarks>Don't sort this file, easier to read this way</remarks>
public static class EditorKeyGestures
{
  public static KeyGesture NextDiagnostic { get; } = new(Key.F8);
  public static KeyGesture PreviousDiagnostic { get; } = new(Key.F8, KeyModifiers.Shift);

  public static KeyGesture CompileBuild { get; } = new(Key.B, KeyModifiers.Control);
  public static KeyGesture CompileBuildAndRun { get; } = new(Key.F5);
  public static KeyGesture CompileRebuild { get; } = new(Key.B, KeyModifiers.Control | KeyModifiers.Shift);

  public static KeyGesture DebugStepOver { get; } = new(Key.F10);
  public static KeyGesture DebugStepInto { get; } = new(Key.F11);
  public static KeyGesture DebugStepOut { get; } = new(Key.F12);
  public static KeyGesture DebugStopDebugging { get; } = new(Key.F5, KeyModifiers.Shift);
  public static KeyGesture DebugToggleBreakpoint { get; } = new(Key.F9);

  public static KeyGesture NewFile { get; } = new(Key.N, KeyModifiers.Control);
  public static KeyGesture OpenFile { get; } = new(Key.O, KeyModifiers.Control);
  public static KeyGesture CloseDocument { get; } = new(Key.F4, KeyModifiers.Control);
  public static KeyGesture Save { get; } = new(Key.S, KeyModifiers.Control);
  public static KeyGesture SaveAll { get; } = new(Key.S, KeyModifiers.Control | KeyModifiers.Alt);
  public static KeyGesture SaveAs { get; } = new(Key.S, KeyModifiers.Control | KeyModifiers.Shift);
}
