# Zero IDE feature checklist

Zero IDE is moving along smoothly and implements A LOT of features. The goal is to earn the badge of an IDE unlike VS Code which is a "code editor".

Below is a snapshot of the Zero IDE roadmap and suggested order of work.

## Feature comparison

The comparison includes bundled add-ins. VS Code entries reflect the desktop installation. Language features vary by language.

✅ Available · 🟡 Partial · 🧩 Requires an additional extension · ❌ No implementation identified in the review


| Feature | [MonoDevelop](https://www.monodevelop.com/) | [Visual Studio](https://learn.microsoft.com/en-us/visualstudio/ide/visual-studio-ide) | [VS Code](https://code.visualstudio.com/docs) | Zero IDE |
| --- | :---: | :---: | :---: | :---: |
| Dockable windows and document tabs | ✅ | ✅ | ✅ | ✅ |
| Welcome page | ✅ | ✅ | ✅ | ✅ |
| Solution Explorer | ✅ | ✅ | 🧩 | ✅ |
| Solution and project files | ✅ | ✅ | 🧩 | ✅ |
| Project and file templates | ✅ | ✅ | 🧩 Project templates | ✅ |
| Project properties | ✅ | ✅ | 🟡 Project file editing | ✅ |
| Build configurations | ✅ | ✅ | ✅ Build tasks | ✅ |
| Multiple compiler providers | ✅ | ✅ | 🟡 External tools | ✅ |
| Syntax highlighting and formatting | ✅ | ✅ | ✅ | ✅ |
| Code completion | ✅ | ✅ | ✅ | 🟡 |
| Find and Replace | ✅ | ✅ | ✅ | ✅ |
| Debugging | ✅ | ✅ | ✅ Node.js | 🟡 |
| Git integration | ✅ | ✅ | ✅ | 🟡 |
| Add-in support and management | ✅ | ✅ | ✅ | ✅ |
| Themes and update checks | ✅ | ✅ | ✅ | ✅ |
| Error List and docked Output | ✅ | ✅ | ✅ Problems and Output | ✅ |
| Find in Files | ✅ | ✅ | ✅ | ✅ |
| Go To Definition and Find All References | ✅ | ✅ | ✅ | ✅ |
| Code folding and refactoring | ✅ | ✅ | ✅ | 🟡 Folding and symbol rename |
| Integrated terminal | Varies by version | ✅ | ✅ | ❌ |
| Test Explorer | ✅ | ✅ | ✅ Test UI¹ | ❌ |
| Custom keyboard shortcuts | ✅ | ✅ | ✅ | ✅ |
| Saved window layouts | ✅ | ✅ | ✅ | ✅ |
| Document recovery | ✅ | ✅ | ✅ | ✅ |
| Project build dependencies | ✅ | ✅ | 🟡 Task ordering | ❌ |

¹ VS Code includes [Test Explorer](https://code.visualstudio.com/docs/debugtest/testing). Testing extensions supply discovery and execution for specific frameworks.

### What distinguishes Zero IDE?

VS Code can [chain build tasks](https://code.visualstudio.com/docs/debugtest/tasks#_compound-tasks), and [C# Dev Kit](https://code.visualstudio.com/docs/csharp/project-management) adds Solution Explorer for .NET projects. Zero IDE ships with a project model for Zero. Opening a `.zero` solution gives F5 the startup project and its configured include directories without requiring a separate launch task.

The Error List opens compiler-reported locations in included files. A useful next milestone is to build referenced projects in dependency order using the same project settings as F5.

## Zero IDE roadmap

Checked items record existing functionality. Open items describe proposed work.

### 1. Build diagnostics

* [x] Show the build status in the toolbar and compiler output in a dockable tab.
* [x] Add structured diagnostics to compiler results, including severity, code, message, file, line and column.
* [x] Stream build logs to a docked Output window.
* [x] Add a filterable [Error List](https://learn.microsoft.com/en-us/visualstudio/ide/error-list-window).
* [x] Jump to the source location on double-click, including files referenced through includes.
* [x] Underline errors in the editor and clear stale diagnostics after a successful rebuild.
* [x] Navigate diagnostics with F8 and Shift+F8.
* [x] Support build cancellation and report elapsed time.

### 2. Search

* [x] Search the active document from the toolbar.
* [x] Add Find and Replace with Ctrl+F and Ctrl+H.
* [x] Search files across a folder, project or solution with Ctrl+Shift+F.
* [x] Show matches in a docked Find Results window.
* [x] Open Replace in Files with Ctrl+Shift+H and preview replacements before applying them.
* [x] Support regular expressions, case sensitivity and whole words.

The **Edit** menu opens a shared floating search tool. Drag its title bar to dock it. Use **F3** and **Shift+F3** to move between matches in the active document. Use **Ctrl+G** for a line number and **Ctrl+P** to filter workspace files by name.

Choose the current document, open documents, current project, entire workspace or selected folder under **Look in**. Separate masks with semicolons, for example `*.zasm;*.zh`. The regular expression option supports .NET capture groups such as `$1` in replacements.

**View > Find Results** reopens the results tab. Double-click a row or press **Enter** to select the match. **Preview All** shows proposed replacements. **Apply All** edits open tabs in memory and saves closed files immediately. If a file changed after the preview, the operation stops and reports how many replacements were already applied.

Workspace text searches skip binary files and unopened files larger than 16 MiB. Folder traversal skips hidden and system entries, symbolic links and repository metadata. Results are limited to 10,000 matches or 64 million UTF-16 code units of retained source and replacement text. Narrow the scope or file mask to replace matches when the preview reaches a limit.

### 3. Workspace reliability

* [x] Prompt to save unsaved changes when closing or switching workspaces.
* [x] Restore tabs, cursor positions, scroll positions and the active build configuration.
* [x] Restore dock layouts and expanded Solution Explorer nodes.
* [x] Detect external edits and warn before overwriting changes.
* [x] Recover unsaved documents after a crash.

See [Workspace sessions and recovery](ide-cached-files.md#workspace-sessions-and-recovery) for storage locations and conflict handling.

### 4. Code intelligence

* [x] Provide code completion through language add-ins.
* [x] Index procedures, labels, variables and imports across project files.
* [x] Add [Go To Definition and Find All References](https://learn.microsoft.com/en-us/visualstudio/ide/navigating-code).
* [x] Support backward and forward navigation.
* [x] Preview symbol renames across files.

See [Code intelligence](index.md#code-intelligence) for shortcuts, supported symbols and rename safeguards.

### 5. Editor productivity

* [x] Support syntax highlighting and document formatting.
* [x] Add code folding, snippets and bookmarks.
* [x] Add Go To Line and quick file navigation.
* [x] Support user-defined keyboard shortcuts.

See [Editor productivity](index.md#editor-productivity) for the command list, keyboard profiles and add-in contract.

### 6. Debugging

* [x] Set breakpoints, pause, continue, step over and inspect registers.
* [ ] Add Step Into and Step Out.
* [ ] Display the call stack, CPU flags and changed register values.
* [ ] Add [Disassembly](https://learn.microsoft.com/en-us/visualstudio/debugger/how-to-use-the-disassembly-window) and Memory windows with Follow in Memory.
* [ ] Support watch expressions, conditional breakpoints and saved breakpoints.

### 7. Solution management

* [x] Open solutions and projects, configure project properties and select a startup project.
* [ ] Add new and existing projects to an open solution.
* [ ] Define project references and build projects in dependency order.
* [ ] Configure per-project builds, launch arguments and working directories.

### 8. Developer tools

* [x] View Git changes and diffs, stage, unstage and commit.
* [ ] Add Git history, branch switching, fetch, pull and push.
* [ ] Open a terminal in the selected project directory.
* [ ] Discover and run tests from a Test Explorer, including output and exit-code checks.

### 9. Extensibility

* [x] Register compiler providers, language support, commands and templates through add-ins.
* [ ] Extend the SDK as diagnostics, navigation, debugging and testing require new providers.
* [ ] Document and test third-party add-in installation and upgrades.

### 10. Release readiness

* [ ] Test the create, edit, build, debug and reopen workflow on supported platforms.
* [ ] Measure startup, large-project search and editor responsiveness.
* [ ] Check keyboard navigation, accessibility and theme contrast.
* [ ] Publish a getting-started guide for the complete workflow.
