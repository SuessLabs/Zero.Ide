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
| Find and Replace | ✅ | ✅ | ✅ | 🟡 |
| Debugging | ✅ | ✅ | ✅ Node.js | 🟡 |
| Git integration | ✅ | ✅ | ✅ | 🟡 |
| Add-in support and management | ✅ | ✅ | ✅ | ✅ |
| Themes and update checks | ✅ | ✅ | ✅ | ✅ |
| Error List and docked Output | ✅ | ✅ | ✅ Problems and Output | ❌ |
| Find in Files | ✅ | ✅ | ✅ | ❌ |
| Go To Definition and Find All References | ✅ | ✅ | ✅ | ❌ |
| Code folding and refactoring | ✅ | ✅ | ✅ | ❌ |
| Integrated terminal | Varies by version | ✅ | ✅ | ❌ |
| Test Explorer | ✅ | ✅ | ✅ Test UI¹ | ❌ |
| Custom keyboard shortcuts | ✅ | ✅ | ✅ | ❌ |
| Saved window layouts | ✅ | ✅ | ✅ | ❌ |
| Document recovery | ✅ | ✅ | ✅ | ❌ |
| Project build dependencies | ✅ | ✅ | 🟡 Task ordering | ❌ |

¹ VS Code includes [Test Explorer](https://code.visualstudio.com/docs/debugtest/testing). Testing extensions supply discovery and execution for specific frameworks.

### What distinguishes Zero IDE?

VS Code can [chain build tasks](https://code.visualstudio.com/docs/debugtest/tasks#_compound-tasks), and [C# Dev Kit](https://code.visualstudio.com/docs/csharp/project-management) adds Solution Explorer for .NET projects. Zero IDE ships with a project model for Zero. Opening a `.zero` solution gives F5 the startup project and its configured include directories without requiring a separate launch task.

A useful next milestone is to build referenced projects in dependency order and let developers jump from a compiler diagnostic to the exact line in an included file. Both features should use the same project settings as F5.

## Zero IDE roadmap

Checked items record existing functionality. Open items describe proposed work.

### 1. Build diagnostics

* [x] Show build status and compiler output in a dialog.
* [ ] Add structured diagnostics to compiler results, including severity, code, message, file, line and column.
* [ ] Stream build logs to a docked Output window.
* [ ] Add a filterable [Error List](https://learn.microsoft.com/en-us/visualstudio/ide/error-list-window).
* [ ] Jump to the source location on double-click, including files referenced through includes.
* [ ] Underline errors in the editor and clear stale diagnostics after a successful rebuild.
* [ ] Navigate diagnostics with F8 and Shift+F8.
* [ ] Support build cancellation and report elapsed time.

### 2. Search

* [x] Search the active document from the toolbar.
* [ ] Add Find and Replace with Ctrl+F and Ctrl+H.
* [ ] Search files across a folder, project or solution with Ctrl+Shift+F.
* [ ] Show matches in a docked Find Results window.
* [ ] Preview replacements across files before applying them.
* [ ] Support regular expressions, case sensitivity and whole words.

### 3. Workspace reliability

* [x] Prompt to save unsaved changes when closing or switching workspaces.
* [ ] Restore tabs, cursor positions, scroll positions and the active build configuration.
* [ ] Restore dock layouts and expanded Solution Explorer nodes.
* [ ] Detect external edits and warn before overwriting changes.
* [ ] Recover unsaved documents after a crash.

### 4. Code intelligence

* [x] Provide code completion through language add-ins.
* [ ] Index procedures, labels, variables and imports across project files.
* [ ] Add [Go To Definition and Find All References](https://learn.microsoft.com/en-us/visualstudio/ide/navigating-code).
* [ ] Support backward and forward navigation.
* [ ] Preview symbol renames across files.

### 5. Editor productivity

* [x] Support syntax highlighting and document formatting.
* [ ] Add code folding, snippets and bookmarks.
* [ ] Add Go To Line and quick file navigation.
* [ ] Support user-defined keyboard shortcuts.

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
