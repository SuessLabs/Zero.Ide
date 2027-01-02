---
title: Zero IDE User Guide
---

# Zero IDE User Guide

## Install on Windows

Use a Windows x64 computer for this walkthrough and source debugging.

1. Open the [latest Zero IDE release](https://github.com/SuessLabs/Zero.Ide/releases/latest).
2. Run the Windows x64 Zero IDE setup, which installs the IDE and the bundled
   compiler under a shared root. For a portable installation, extract the full
   archive and keep the `ide` and `bin` directories beside each other.
3. Launch `ide/Zero.Ide.exe`. If needed, open **Tools > Options > Languages > Zero Compiler**
   to select `bin/zero.exe`. The IDE discovers the sibling compiler when the
   compiler setting is blank.

The IDE and compiler have independent versions. The setup and portable archive
bundle a compatible pair. See [Build from source](building.md) for development
and packaging instructions.

## Create your first project

1. Select **New Project...** on the Welcome Page or **File > New Project...**.
2. Choose **Zero Assembly > Console Project** and click **Next**.
3. Name the project `HelloZero`. Choose a parent folder and check the preview.
4. Click **Next** to create and open `HelloZero.zero`. Expand the project in Solution Explorer and double-click `HelloZero.zasm`.
5. Choose **Build > Build** (`Ctrl+B`) to compile or press **F5** to debug the startup project.

To add a file, right-click the project in Solution Explorer and choose **Add New File...**. Pick a template, enter a filename and click **Create**. The project keeps its current startup entry.

See [Custom projects, templates, and language add-ins](ide-addins--custom-project-and-templates.md) to contribute a template.

## Start with a single assembly file

1. Create a writable folder named `HelloZero`, then select it with **File > Open Folder...**.
2. Choose **File > New...** (`Ctrl+N`), select **ZASM > Console source**, enter `hello` and click **Create**.
3. Choose **File > Save As...** and save `hello.zasm` in the folder. See [Hello, Zero Assembly](https://suesslabs.github.io/Zero.Language/zasm/zasm-01-05-hello-zero-assembly.html) for the language walkthrough.
4. Choose **Build > Build** (`Ctrl+B`). Open **Build > Build Output...** to see the compiler's output and diagnostics.
5. Choose **Build > Run Without Debugging** to launch the program. To keep
   console output visible after it exits, run the generated executable from
   an open terminal.

Use [Project Properties](ide-addins--project-config.md) to define named builds.
Zero Assembly writes artifacts under `bin/<configuration>/`
beside the source file. For a Debug build of this example, open
`bin/Debug/hello.exe` from the terminal.
If the compiler reports a missing header, check the selected compiler path and
keep the installed `include` directory with the compiler distribution.

## Code intelligence

Place the caret on a symbol and choose a command from **Edit**.

| Shortcut | Command | Result |
| --- | --- | --- |
| F12 | Go To Definition | Opens the declaration or lists multiple candidates in Find Results. |
| Shift+F12 | Find All References | Lists declarations and uses. Double-click a row to jump to it. |
| F2 | Rename Symbol | Previews a new identifier in Find Results. Choose **Apply All** to confirm. |
| Alt+Left / Alt+Right | Navigate Back / Forward | Revisits earlier locations after a jump. |

The IDE indexes the active file's project on demand, including linked files and collapsed folders. An open folder supplies the scope when working without a manifest. A standalone file uses its own buffer. Unsaved editor text takes precedence over disk contents.

The Zero language add-in recognizes assembly labels, named `db` data and imports. The NSIS add-in recognizes functions, variables, defines, macros and jump labels. The index uses source tokens and does not expand macros or evaluate conditional compilation. Review the matches before applying a rename.

Rename requires one unambiguous declaration. External imports and configured project entry points are protected. Open documents remain unsaved and support Undo. Closed files are written directly with their original encoding. If a file changes after preview, run the command again. The IDE checks each write separately, so a failure during application can leave earlier files changed.

Language add-ins opt in by implementing [ISymbolProvider](../../source/Zero.Ide.Extensibility/Projects/ISymbolProvider.cs) on their registered project binding. The host queries the binding for all registered source and header extensions. Return ordered, non-overlapping UTF-16 spans for each identifier. Use the same `Kind` for declarations and uses in the same namespace, and a distinct value for each local scope. See the [Zero binding](../../source/Addins/Zero.Ide.Addins.ZeroLanguage/ZeroProjectBinding.Symbols.cs) and [NSIS binding](../../source/Addins/Zero.Ide.Addins.NsisLanguage/NsisProjectBinding.Symbols.cs).

## Editor productivity

Use **Tools > Options > Environment > Keyboard** to choose **Zero IDE** (the default) or **Visual Studio Based**. Select a command, focus the shortcut field and press the desired combination. **Clear** removes the assignment. **Reset Profile** restores the selected profile's defaults. **Apply** updates the menus and all open IDE windows immediately. **OK** also closes Options. Each profile keeps its own overrides in the `[Keyboard]` section of `settings.ini`.

| Command | Zero IDE | Visual Studio Based |
| --- | --- | --- |
| Insert Snippet | Ctrl+J | Ctrl+J |
| Toggle Folding | Ctrl+M, Ctrl+M | Ctrl+M, Ctrl+M |
| Collapse All / Expand All | Ctrl+Shift+M / Ctrl+Alt+M | Ctrl+Shift+M / Ctrl+Alt+M |
| Toggle Bookmark | Ctrl+K, Ctrl+K | Ctrl+K, Ctrl+K |
| Next / Previous Bookmark | Alt+F2 / Alt+Shift+F2 | F2 / Shift+F2 |
| Clear All Bookmarks | Ctrl+Shift+F2 | Ctrl+Shift+F2 |
| Build / Rebuild | Ctrl+B / Ctrl+Shift+B | Ctrl+Shift+B / Ctrl+Alt+B |
| Save All / Save As | Ctrl+Alt+S / Ctrl+Shift+S | Ctrl+Shift+S / Ctrl+Alt+S |
| Go To File | Ctrl+P | Ctrl+T |
| Rename Symbol | F2 | Ctrl+R |

Each command accepts a single combination or a two-step chord. For example, hold **Ctrl**, press and release **K**, then press **K** again to toggle a bookmark. The status bar shows when the IDE is waiting for the second step. Press **Esc** to cancel or wait three seconds.

In the shortcut field, press both combinations within three seconds to record a chord. Start with a function key or a key with Ctrl, Alt or Meta. Chords can share a first step when their second steps differ. A standalone shortcut cannot also start a chord. If an existing single-key assignment occupies a new default chord prefix, the IDE keeps the custom assignment and leaves that chord unassigned.

### Outlining and snippets

Under **Edit > Outlining**, toggle the block containing the caret or collapse and expand the entire document. You can also click the folding margin. The Zero add-in folds instructions under labels. NSIS supports nested sections, section groups, functions, macros and conditional directives.

Choose **Edit > Insert Snippet** with an empty selection to browse templates. Type a complete shortcut and press **Ctrl+J** to expand it directly. The editor preserves the surrounding indentation and line endings. Undo removes the expansion in one step.

* Zero Assembly offers `proc`, `loop`, `str` and `target`.
* NSIS offers `section`, `function`, `macro` and `ifdef`.

Language add-ins implement [IEditorProductivityProvider](../../source/Zero.Ide.Extensibility/Editor/IEditorProductivityProvider.cs) on their registered project binding. Return nested or disjoint fold ranges measured in UTF-16 offsets. Snippet bodies use line feeds for new lines, tabs for indentation levels and an optional `$end$` marker for the final caret position.

### Bookmarks

Use **Edit > Bookmarks** to mark the current line, navigate in either direction or clear marks across open documents. A blue gutter marker follows the line as you edit. Navigation wraps across open tabs. The workspace session saves bookmark line numbers for the tabs it restores.

## Debug a program

Set a breakpoint on an instruction with `F9`, then press `F5` to start
debugging. The debugger starts paused at entry. Press `F5` again to continue
to the breakpoint. Use the docked debugger panel to inspect registers while
execution is paused. Press `F10` to step over the current instruction or call,
and `Shift+F5` to stop the session.

Standalone debugging uses Debug. Projects keep the selected configuration and generate a debug map. Save changes to included headers
before starting. Source editors are read-only during the session. See the
[debugger guide](https://suesslabs.github.io/Zero.Language/debugger/) for
source maps and current debugger capabilities.
