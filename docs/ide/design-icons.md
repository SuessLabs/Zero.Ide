---
title: Zero IDE Icon Library
---

# Icon Library

[Design Guideline Principles](design.md) · [Guidelines](design-guidelines.md) · [Colors](design-colors.md)

## Symbolics

Draw new Symbolics as **16×16 px SVGs** with a `viewBox="0 0 16 16"`.
Use them at **16×16, 32×32, 64×64, or 128×128 px**. Use only these sizes
so one unit in the source grid scales to a whole number of output pixels.
Align major edges to the grid, and check thin strokes at 16×16 px.

<svg width="16" height="16" aria-hidden="true"><use href="../images/ide-symbols.svg#IconSearch"></use></svg> <svg width="32" height="32" aria-hidden="true"><use href="../images/ide-symbols.svg#IconSearch"></use></svg> <svg width="64" height="64" aria-hidden="true"><use href="../images/ide-symbols.svg#IconSearch"></use></svg> <svg width="128" height="128" aria-hidden="true"><use href="../images/ide-symbols.svg#IconSearch"></use></svg>

The previews below use the IDE's existing Avalonia vector geometry. Some
existing paths have larger coordinate grids or different control-specific
display sizes. The 16×16 authoring grid applies to new Symbolic SVGs. Use the
control's theme foreground for monochrome glyphs and add an accessible name
to icon-only controls.

## Editor and debugger

| Preview | Purpose | Geometry key |
| --- | --- | --- |
| <svg width="32" height="32" aria-hidden="true"><use href="../images/ide-symbols.svg#IconNewFile"></use></svg> | New file | `IconNewFile` |
| <svg width="32" height="32" aria-hidden="true"><use href="../images/ide-symbols.svg#IconOpenFile"></use></svg> | Open file or workspace | `IconOpenFile` |
| <svg width="32" height="32" aria-hidden="true"><use href="../images/ide-symbols.svg#IconSaveFile"></use></svg> | Save file | `IconSaveFile` |
| <svg width="32" height="32" aria-hidden="true"><use href="../images/ide-symbols.svg#IconUndo"></use></svg> | Undo | `IconUndo` |
| <svg width="32" height="32" aria-hidden="true"><use href="../images/ide-symbols.svg#IconRedo"></use></svg> | Redo | `IconRedo` |
| <svg width="32" height="32" aria-hidden="true"><use href="../images/ide-symbols.svg#IconSearch"></use></svg> | Search current file | `IconSearch` |
| <svg width="32" height="32" aria-hidden="true"><use href="../images/ide-symbols.svg#IconPlay"></use></svg> | Play or run | `IconPlay` |
| <svg width="32" height="32" aria-hidden="true"><use href="../images/ide-symbols.svg#DebugPause"></use></svg> | Pause debugging | `DebugPlayIcon` |
| <svg width="32" height="32" aria-hidden="true"><use href="../images/ide-symbols.svg#DebugStepOver"></use></svg> | Step over | `Inline path` |
| <svg width="32" height="32" aria-hidden="true"><use href="../images/ide-symbols.svg#DebugStop"></use></svg> | Stop debugging | `Inline path` |

## Workspace and templates

| Preview | Purpose | Geometry key |
| --- | --- | --- |
| <svg width="32" height="32" aria-hidden="true"><use href="../images/ide-symbols.svg#IconRefresh"></use></svg> | Refresh workspace | `IconRefresh` |
| <svg width="32" height="32" aria-hidden="true"><use href="../images/ide-symbols.svg#IconFolder"></use></svg> | Folder | `IconFolder` |
| <svg width="32" height="32" aria-hidden="true"><use href="../images/ide-symbols.svg#IconFolderOpen"></use></svg> | Open folder | `IconFolderOpen` |
| <svg width="32" height="32" aria-hidden="true"><use href="../images/ide-symbols.svg#IconWorkspaceOpen"></use></svg> | Open workspace item | `IconWorkspaceOpen` |
| <svg width="32" height="32" aria-hidden="true"><use href="../images/ide-symbols.svg#IconRename"></use></svg> | Rename | `IconRename` |
| <svg width="32" height="32" aria-hidden="true"><use href="../images/ide-symbols.svg#IconRemoveFromProject"></use></svg> | Remove from project | `IconRemoveFromProject` |
| <svg width="32" height="32" aria-hidden="true"><use href="../images/ide-symbols.svg#IconDeleteFile"></use></svg> | Delete file | `IconDeleteFile` |
| <svg width="32" height="32" aria-hidden="true"><use href="../images/ide-symbols.svg#IconCodeCleanup"></use></svg> | Code cleanup | `IconCodeCleanup` |
| <svg width="32" height="32" aria-hidden="true"><use href="../images/ide-symbols.svg#IconFileExplorer"></use></svg> | Show in file explorer | `IconFileExplorer` |
| <svg width="32" height="32" aria-hidden="true"><use href="../images/ide-symbols.svg#TerminalIcon"></use></svg> | Terminal template | `TerminalIcon` |

## Source files

* [ToolbarIcons.axaml](https://github.com/SuessLabs/Zero.Ide/blob/HEAD/source/Zero.Ide/Themes/ToolbarIcons.axaml) contains the shared editor and workspace geometry.
* [MainWindow.axaml](https://github.com/SuessLabs/Zero.Ide/blob/HEAD/source/Zero.Ide/Views/MainWindow.axaml) contains the debugger's Step Over and Stop paths. [MainWindowViewModel.Debug.cs](https://github.com/SuessLabs/Zero.Ide/blob/HEAD/source/Zero.Ide/ViewModels/MainWindowViewModel.Debug.cs) provides the play and pause geometry.
* [NewProjectDialogView.axaml](https://github.com/SuessLabs/Zero.Ide/blob/HEAD/source/Zero.Ide/Views/Dialogs/NewProjectDialogView.axaml) contains the terminal template glyph.
* [Tomato.svg](https://github.com/SuessLabs/Zero.Ide/blob/HEAD/source/Addins/Zero.Ide.Addins.Pomodoro/Tomato.svg) is the Pomodoro add-in's standalone SVG.
* [IDE symbol sprite](../images/ide-symbols.svg) contains the reusable SVG paths and opens as a labeled preview grid.
