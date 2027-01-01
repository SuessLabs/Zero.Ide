// Copyright 2026-2027 Xeno Innovations, Inc.
// See the LICENSE file in the project root for more information.
// File: KeyboardShortcuts.cs

using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Windows.Input;
using Avalonia.Controls;
using Avalonia.Input;
using Zero.Ide.Core.Models;
using Zero.Ide.ViewModels;

namespace Zero.Ide.Input;

/// <summary>Defines a configurable IDE command and its default keyboard gestures.</summary>
/// <param name="Id">Stable settings key for the command.</param>
/// <param name="Title">Command name displayed in Keyboard options.</param>
/// <param name="Default">Zero IDE gesture.</param>
/// <param name="Resolve">Looks up the command in the current shell.</param>
/// <param name="VisualStudio">Alternative gesture for Visual Studio Based, or null to share the Zero default.</param>
internal sealed record ShortcutDefinition(string Id, string Title, KeyGesture Default,
  Func<MainWindowViewModel, ICommand> Resolve, KeyGesture? VisualStudio = null);

/// <summary>Shares the command catalog and live keyboard bindings between docked and floating windows.</summary>
internal static class KeyboardShortcuts
{
  internal static readonly ShortcutDefinition[] Commands =
  [
    new("Find", "Find", EditorKeyGestures.Find, s => s.Search.CmdFind),
    new("Replace", "Replace", EditorKeyGestures.Replace, s => s.Search.CmdReplace),
    new("FindInFiles", "Find In Files", EditorKeyGestures.FindInFiles, s => s.Search.CmdFindInFiles),
    new("ReplaceInFiles", "Replace In Files", EditorKeyGestures.ReplaceInFiles, s => s.Search.CmdReplaceInFiles),
    new("FindNext", "Find Next", EditorKeyGestures.FindNext, s => s.Search.CmdFindNext),
    new("FindPrevious", "Find Previous", EditorKeyGestures.FindPrevious, s => s.Search.CmdFindPrevious),
    new("GoToLine", "Go To Line", EditorKeyGestures.GoToLine, s => s.Search.CmdGoToLine),
    new("GoToFile", "Go To File", EditorKeyGestures.GoToFile, s => s.Search.CmdGoToFile, KeyGesture.Parse("Ctrl+T")),
    new("GoToDefinition", "Go To Definition", EditorKeyGestures.GoToDefinition, s => s.CmdGoToDefinition),
    new("FindAllReferences", "Find All References", EditorKeyGestures.FindAllReferences, s => s.CmdFindAllReferences),
    new("RenameSymbol", "Rename Symbol", EditorKeyGestures.RenameSymbol, s => s.CmdRenameSymbol, KeyGesture.Parse("Ctrl+R")),
    new("NavigateBack", "Navigate Back", EditorKeyGestures.NavigateBack, s => s.CmdNavigateBack),
    new("NavigateForward", "Navigate Forward", EditorKeyGestures.NavigateForward, s => s.CmdNavigateForward),
    new("NextDiagnostic", "Next Diagnostic", EditorKeyGestures.NextDiagnostic, s => s.CmdNextDiagnostic),
    new("PreviousDiagnostic", "Previous Diagnostic", EditorKeyGestures.PreviousDiagnostic, s => s.CmdPreviousDiagnostic),
    new("NewFile", "New File", EditorKeyGestures.NewFile, s => s.CmdNew),
    new("OpenFile", "Open File", EditorKeyGestures.OpenFile, s => s.CmdOpen),
    new("Save", "Save", EditorKeyGestures.Save, s => s.CmdSave),
    new("SaveAs", "Save As", EditorKeyGestures.SaveAs, s => s.CmdSaveAs, KeyGesture.Parse("Ctrl+Alt+S")),
    new("SaveAll", "Save All", EditorKeyGestures.SaveAll, s => s.CmdSaveAll, KeyGesture.Parse("Ctrl+Shift+S")),
    new("CloseDocument", "Close Document", EditorKeyGestures.CloseDocument, s => s.CmdCloseDocument),
    new("CompileBuildAndRun", "Start / Continue", EditorKeyGestures.CompileBuildAndRun, s => s.CmdStart),
    new("CompileBuild", "Build", EditorKeyGestures.CompileBuild, s => s.CmdBuild, KeyGesture.Parse("Ctrl+Shift+B")),
    new("CompileRebuild", "Rebuild", EditorKeyGestures.CompileRebuild, s => s.CmdRebuild, KeyGesture.Parse("Ctrl+Alt+B")),
    new("DebugStepOver", "Step over", EditorKeyGestures.DebugStepOver, s => s.CmdDebugStepOver),
    new("DebugToggleBreakpoint", "Toggle breakpoint", EditorKeyGestures.DebugToggleBreakpoint, s => s.CmdToggleBreakpoint),
    new("DebugStopDebugging", "Stop debugging", EditorKeyGestures.DebugStopDebugging, s => s.CmdDebugStop),
    new("ToggleBookmark", "Toggle Bookmark", KeyGesture.Parse("Ctrl+F2"), s => s.CmdToggleBookmark),
    new("NextBookmark", "Next Bookmark", KeyGesture.Parse("Alt+F2"), s => s.CmdNextBookmark, KeyGesture.Parse("F2")),
    new("PreviousBookmark", "Previous Bookmark", KeyGesture.Parse("Alt+Shift+F2"), s => s.CmdPreviousBookmark, KeyGesture.Parse("Shift+F2")),
    new("ClearBookmarks", "Clear Bookmarks", KeyGesture.Parse("Ctrl+Shift+F2"), s => s.CmdClearBookmarks),
    new("ToggleFold", "Toggle Fold", KeyGesture.Parse("Ctrl+M"), s => s.CmdToggleFold),
    new("FoldAll", "Fold All", KeyGesture.Parse("Ctrl+Shift+M"), s => s.CmdFoldAll),
    new("UnfoldAll", "Unfold All", KeyGesture.Parse("Ctrl+Alt+M"), s => s.CmdUnfoldAll),
    new("InsertSnippet", "Insert Snippet", KeyGesture.Parse("Ctrl+J"), s => s.CmdInsertSnippet),
    new("FormatDocument", "Format Document", KeyGesture.Parse("Ctrl+Alt+F"), s => s.CmdFormatDocument),
    new("Clean", "Clean", KeyGesture.Parse("Ctrl+Alt+C"), s => s.CmdClean),
  ];

  /// <summary>Installs only IDE-owned bindings and refreshes them whenever Options applies a keyboard change.</summary>
  /// <param name="window">Main window or floating dock host.</param>
  /// <param name="shell">Owner of the shared command instances.</param>
  internal static void Attach(Window window, MainWindowViewModel shell)
  {
    var installed = new List<KeyBinding>();
    Update();
    shell.PropertyChanged += Changed;
    window.Closed += (_, _) => shell.PropertyChanged -= Changed;

    void Changed(object? sender, PropertyChangedEventArgs args)
    {
      if (args.PropertyName == nameof(shell.Shortcuts))
        Update();
    }

    void Update()
    {
      foreach (var binding in installed)
        window.KeyBindings.Remove(binding);

      installed.Clear();
      foreach (var command in Commands)
      {
        if (shell.Shortcuts[command.Id] is not { } gesture)
          continue;

        var binding = new KeyBinding { Gesture = gesture, Command = command.Resolve(shell) };
        installed.Add(binding);
        window.KeyBindings.Add(binding);
      }
    }
  }

  /// <summary>Parses a single shortcut while protecting text input and native editing commands.</summary>
  /// <param name="text">Gesture text, or an empty string to clear a binding.</param>
  internal static KeyGesture? Parse(string text)
  {
    if (string.IsNullOrWhiteSpace(text))
      return null;

    var gesture = KeyGesture.Parse(text.Trim());
    var key = gesture.Key;
    var modifiers = gesture.KeyModifiers;

    // Reject non-combined key functions.
    if (!Enum.IsDefined(key) ||
        key is Key.None or Key.LeftCtrl or Key.RightCtrl or Key.LeftAlt or Key.RightAlt or Key.LeftShift or Key.RightShift or Key.LWin or Key.RWin ||
        (key is < Key.F1 or > Key.F24 && (modifiers & (KeyModifiers.Control | KeyModifiers.Alt | KeyModifiers.Meta)) == 0))
    {
      throw new ArgumentException("Use a function key or combine a key with Ctrl, Alt or Meta.");
    }

    if (modifiers == KeyModifiers.Control && key is Key.A or Key.C or Key.V or Key.X or Key.Y or Key.Z or Key.Space)
      throw new ArgumentException($"{gesture} is reserved for editing.");

    return gesture;
  }

  /// <summary>Resolves a profile, falling back to defaults if the settings were edited incorrectly.</summary>
  /// <param name="settings">Saved keyboard profiles.</param>
  /// <param name="visualStudio">Whether to read the Visual Studio Based profile.</param>
  internal static Dictionary<string, KeyGesture?> Read(IdeSettings settings, bool visualStudio)
  {
    var result = new Dictionary<string, KeyGesture?>();
    foreach (var command in Commands)
      result.Add(command.Id, visualStudio ? command.VisualStudio ?? command.Default : command.Default);

    var encoded = visualStudio ? settings.VisualStudioShortcuts : settings.ZeroShortcuts;
    if (encoded.Length == 0)
      return result;

    try
    {
      foreach (var pair in encoded.Split(';', StringSplitOptions.RemoveEmptyEntries))
      {
        var parts = pair.Split('=', 2);
        if (parts.Length == 2 && result.ContainsKey(parts[0]))
          result[parts[0]] = Parse(parts[1]);
      }

      Validate(result);
      return result;
    }
    catch (Exception ex) when (ex is ArgumentException or FormatException or OverflowException)
    {
      return Read(IdeSettings.Default, visualStudio);
    }
  }

  /// <summary>Rejects duplicate assignments before any changes are saved.</summary>
  /// <param name="map">Proposed assignments for one profile.</param>
  internal static void Validate(IReadOnlyDictionary<string, KeyGesture?> map)
  {
    var assigned = new Dictionary<KeyGesture, string>();
    foreach (var command in Commands)
      if (map[command.Id] is { } gesture && !assigned.TryAdd(gesture, command.Title))
        throw new ArgumentException($"{gesture} is assigned to both {assigned[gesture]} and {command.Title}.");
  }
}
