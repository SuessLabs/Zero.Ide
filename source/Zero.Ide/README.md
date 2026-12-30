# Zero.Ide

Zero.Ide is the Avalonia desktop host. It composes the shell, opens workspaces, hosts docked documents and connects built-in features to add-ins. [App.axaml.cs](App.axaml.cs) registers services, Prism dialogs and the main window.

Keep reusable add-in contracts in [Zero.Ide.Extensibility](../Zero.Ide.Extensibility/README.md). Third-party add-ins should depend on that SDK. Treat the host namespaces below as implementation details, including public types used by AXAML.

## Finding a feature

Match the namespace to the folder. Use the same feature name under `Zero.Ide.Views` and `Zero.Ide.ViewModels` when a feature needs both. For example, [EditorView](Views/Editor/EditorView.axaml) binds to [EditorViewModel](ViewModels/Editor/EditorViewModel.cs).

| Feature | View namespace under `Zero.Ide` | Presentation state |
| --- | --- | --- |
| Shell | `Views` | `ViewModels.MainWindowViewModel` and its partial files |
| Add-in management and contributed panels | `Views.Addins` | Management services and add-in panel models |
| Debugger | `Views.Debugging` | `ViewModels.Debugging` |
| About, New File and New Project | `Views.Dialogs` | `ViewModels.Dialogs` |
| Text editor and editor prompts | `Views.Editor` | `ViewModels.Editor` |
| IDE preferences | `Views.Options` | `ViewModels.Options` |
| Project Properties | `Views.ProjectProperties` | `ViewModels.ProjectProperties`, `Docking.ProjectPropertiesDocument` and `ProjectProperties.Pages` |
| Welcome tab | `Views.Welcome` | `Docking.WelcomePageDocument` |
| Solution Explorer | `Views.Workspace` | `ViewModels.Workspace` |

## Placing new code

* Keep one top-level type per C# file, including internal types. Match the file name to the type. Keep partial declarations in the same namespace and use a responsibility suffix such as `MainWindowViewModel.Workspace.cs`.
* Keep an AXAML file beside its `.axaml.cs` code-behind. Match `x:Class` to the full view name and use `x:DataType` for compiled bindings. Keep focus, pointer handling, visual tree events and control adapters in the view.
* Put observable state, command availability and presentation logic in a view model. Use `ViewModelBase` for ordinary bindable models. A dock document or tool can already supply the required state.
* Keep tab activation, lifetime and view resolution in `Zero.Ide.Docking`. Check [DockViewLocator](Docking/DockViewLocator.cs) when adding or moving a docked view.
* Create floating tools through [EditorDockFactory](Docking/EditorDockFactory.cs). The native host releases its tools after a successful close, including hidden tabs. A tool's show command should supply its default placement when it has no owner. Keep window cleanup in the factory so every tool shares the same behavior.
* Keep reusable controls in `Zero.Ide.Controls` and tree models in `Zero.Ide.Models`. Use the [host services guide](Services/README.md) to locate operations under `Zero.Ide.Services` by feature.
* Keep add-in discovery and context integration in `Zero.Ide.Addins` and shell command dispatch in `Zero.Ide.Commands`.
* Put language-specific project behavior and compiler settings in the relevant [add-in](../Addins/). Share host pages only when the settings apply across project types.

## Options and Project Properties

[Options](ViewModels/Options/OptionsDialogViewModel.cs) edits user preferences. Each [AddinOptionField](ViewModels/Options/AddinOptionField.cs) holds the editable value of one provider-defined option.

[Project Properties](Views/ProjectProperties/ProjectPropertiesView.axaml) edits a project's XML draft. The [document](Docking/ProjectPropertiesDocument.cs) combines built-in pages from [ProjectProperties/Pages](ProjectProperties/Pages/) with providers registered at `/Zero/Ide/ProjectProperties`. It manages the selected configuration, dirty state, validation and persistence.

| Tree entry | Built-in provider | Scope |
| --- | --- | --- |
| Application → Package | `PackageMetadataPage` | Project |
| Build → General | `RunSettingsPage` | Selected configuration |
| Build → Configurations | `BuildConfigurationsPage` | Project |
| Packages → Dependencies | `DependenciesPage` | Project |
| Source Code → Code Formatting | `CodeFormattingPage` | Project |
| Source Code → Standard Header | `StandardHeaderPage` | Project |

Use `ProjectFormPage` for standard fields and `ProjectPropertiesPage` for custom controls. Load fields in `Initialize()`, check edits in `ValidateChanges()` and update the draft in `ApplyChanges()`. Configuration list commands already edit the document draft, so `BuildConfigurationsPage.ApplyChanges()` has no additional work. Keep disk writes in the document save flow. See the [project configuration guide](../../docs/ide/ide-addins--project-config.md) for the provider contract.

### Configuration editing and launch settings

[BuildConfigurationsView](Views/ProjectProperties/BuildConfigurationsView.axaml) binds to [BuildConfigurationsViewModel](ViewModels/ProjectProperties/BuildConfigurationsViewModel.cs). The view model holds the proposed name and the add and remove commands. The list and the toolbar selector share the document's `Configuration` and `Configurations`. The document validates names, protects Debug and Release, and tracks changes to the draft. Selecting a different configuration alone leaves the project clean.

The active project binding supplies `IProjectBinding.RunsInstaller`. [RunSettingsPage](ProjectProperties/Pages/RunSettingsPage.cs) uses that capability to show an installer directory hint for NSIS or a startup source directory hint and environment editor for Zero Assembly. Both support arguments and a working directory. New installer bindings get the same behavior without adding file suffix checks to the host.

## Shell responsibilities

[MainWindowViewModel](ViewModels/MainWindowViewModel.Properties.cs) routes commands and coordinates tabs. Keep operations that depend on one component with that component.

* [SolutionExplorerViewModel](ViewModels/Workspace/SolutionExplorerViewModel.cs) locates loaded projects by path and resolves formatting preferences for project files.
* [EditorViewModel](ViewModels/Editor/EditorViewModel.cs) applies the selected formatter with project settings or IDE defaults. A changed buffer produces one undo step.
* [EditorDocument](Docking/EditorDocument.cs) refreshes a clean XML editor after a properties save. It checks the file and editor revision again after reading so a delayed read cannot replace intervening edits.

## Future work on cross-platform top-edge resizing for floating windows

**Reproduce the original bug.** Open Find and Replace with `Ctrl+F` or float Output. In a normal, resizable window, drag the top edge and both upper corners. With the Windows workaround disabled, the sides and bottom resize, but the top acts like a title-bar drag area. On Windows, Dock's `PART_Grip` covered the top strip and a native hit test at its center returned `HTCLIENT`. The interaction between Dock's grip and Avalonia's extended window decorations is the starting point for investigation. Ownership of the upstream bug is unconfirmed.

**Current Windows workaround.** [EditorDockFactory.CreateHostWindow](Docking/EditorDockFactory.cs) calls [FloatingWindowResize.Attach](Docking/FloatingWindowResize.cs) for every floating host. The Windows hook intercepts `WM_NCHITTEST` for extended decorations and converts signed screen pixels to device-independent client coordinates. For a resizable window in the normal state, the top 6 units return `HTTOP`, with `HTTOPLEFT` and `HTTOPRIGHT` in the outermost 8 units on each side. The rest of the title bar remains available for dragging. Linux and macOS skip the hook.

### Proposed Avalonia implementation

1. Recheck the versions in [Directory.Packages.props](../Directory.Packages.props) and reproduce with a minimal Dock `HostWindow` before adding another workaround. The original investigation used Avalonia 11.3.23 and Dock.Avalonia 11.3.11.22.
2. Consider a shared `Docking/FloatingHostWindow.cs` derived from `HostWindow`, created by `EditorDockFactory.CreateHostWindow`. Preserve the factory's keyboard shortcuts and native close cleanup. Keep resize handling shared across tools and documents.
3. Reuse the geometry in `FloatingWindowResize.HitTest` to choose `WindowEdge.North`, `NorthWest` or `NorthEast`. Show the matching resize cursor and intercept left-button presses before `PART_Grip` starts moving the window. Call [Window.BeginResizeDrag](https://api-docs.avaloniaui.net/docs/M_Avalonia_Controls_Window_BeginResizeDrag) and handle only presses in an active resize zone. Leave native borders and title-bar controls alone elsewhere.
4. Verify the backend before consuming pointer events. In the inspected Avalonia 11.3.23 assemblies, X11 delegated resizing to the window manager and the macOS implementation returned without resizing. See [Avalonia issue #3834](https://github.com/AvaloniaUI/Avalonia/issues/3834). Neither platform was tested interactively. Prefer native decorations where custom resizing is unavailable. Keep the Windows hook until a replacement passes native checks, and avoid enabling both handlers for the same edge.

### Verification before retiring the Windows hook

* Extend [FloatingToolTests.TopResizeLeavesOtherWindowInputAlone](../Zero.Ide.Tests/FloatingToolTests.cs) for edge selection, corners, title-bar input, fixed-size windows, maximized windows and full-screen windows.
* Test actual pointer drags on Windows, Linux and macOS with a floating tool and a floating editor. Check all edges and corners, title-bar dragging, docking, close and reopen. Headless tests alone cannot verify native window-manager behavior.
* Repeat at different display scales and on a monitor to the left of the primary display to catch coordinate conversion errors.

## Documentation and verification

* Use two spaces for indentation. Document types, constructors, properties, events and methods, including private handlers. Explain the purpose, scope and relevant side effects.
* Keep short XML elements on one line, including their opening and closing tags. Wrap longer descriptions when that improves readability.
* Use `<summary>`, one `<param>` per parameter including primary constructor parameters, and `<typeparam>` for type parameters. Include `<returns>` for non-void methods, describing the result of asynchronous work. Omit it for constructors and `void` methods.
* When moving a type, check C# imports, AXAML namespace aliases, compiled bindings, data templates, Prism registrations, docking mappings, tests and documentation links.
* Run the IDE tests from the repository root. Include headless tests for view resolution and exercise both project bindings when changing shared properties.

```powershell
dotnet test source/Zero.Ide.Tests/Zero.Ide.Tests.csproj
```
