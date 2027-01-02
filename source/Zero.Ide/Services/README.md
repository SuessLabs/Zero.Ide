# Zero IDE host services

Services implement operations that the [desktop host](../README.md) coordinates across editors, workspaces and add-ins. Import the feature namespace that owns the operation. Add-in authors should reference the [add-in SDK](../../Zero.Ide.Extensibility/README.md) for extension contracts.

## Namespace guide

Each folder below corresponds to a namespace under `Zero.Ide.Services`.

| Folder | Responsibility | Start here |
| --- | --- | --- |
| [Build](Build/) | Route build and clean requests to the compiler provider selected by the saved file type. | [ICompilerService](Build/ICompilerService.cs) |
| [Debugging](Debugging/) | Connect the native debug session to the Avalonia dispatcher. | [IdeDebugSession](Debugging/IdeDebugSession.cs) |
| [Dialogs](Dialogs/) | Show Prism dialogs, confirmations, file pickers and platform file selection. | [IEditorDialogService](Dialogs/IEditorDialogService.cs) |
| [Editor](Editor/) | Expose text control actions and preserve encoding and file hashes during saves. | [IEditorActions](Editor/IEditorActions.cs), [EditorFile](Editor/EditorFile.cs) |
| [Events](Events/) | Deliver ordered, asynchronous notifications to local subscribers. | [IIdeEventService](Events/IIdeEventService.cs) |
| [Execution](Execution/) | Coordinate save, validation, compilation, launch and process monitoring. | [EditorExecutionCoordinator](Execution/EditorExecutionCoordinator.cs), [IProgramRunner](Execution/IProgramRunner.cs) |
| [Projects](Projects/) | Index language bindings and parse named build configurations. | [ProjectBindings](Projects/ProjectBindings.cs), [ProjectConfigurations](Projects/ProjectConfigurations.cs) |
| [Updates](Updates/) | Discover releases, verify downloaded installers and start installation. | [IUpdateService](Updates/IUpdateService.cs) |
| [Workspace](Workspace/) | Load and persist project and solution manifests, build workspace trees and track recent workspaces. | [ProjectWorkspaceLoader](Workspace/ProjectWorkspaceLoader.cs), [RecentWorkspaceService](Workspace/RecentWorkspaceService.cs) |

Related types live alongside their owners.

* [AddinContext](../Addins/AddinContext.cs) in `Zero.Ide.Addins` exposes the SDK's `IIdeExtensionContext` to extensions.
* [IdeCommandService](../Commands/IdeCommandService.cs) in `Zero.Ide.Commands` connects SDK command requests to the shell.
* [Event payloads](../Events/) live in `Zero.Ide.Events`. Retain the subscription token and dispose it when the listener closes. Dispatch UI changes to the Avalonia UI thread.
* [ISettingsService](../../Zero.Ide.Core/Services/ISettingsService.cs) and [IniSettingsService](../../Zero.Ide.Core/Services/IniSettingsService.cs) belong to `Zero.Ide.Core.Services`. Their settings types, [IdeSettings](../../Zero.Ide.Core/Models/IdeSettings.cs) and [IdeTheme](../../Zero.Ide.Core/Models/IdeTheme.cs), belong to `Zero.Ide.Core.Models`.

## Following an operation

**Build and run.** The shell prepares an [EditorExecutionRequest](Execution/EditorExecutionRequest.cs). The coordinator registers transitions and runs one request at a time. [ExecutionRun](Execution/EditorExecutionCoordinator.ExecutionRun.cs) holds the request's mutable state and performs each stage. The [private states](Execution/EditorExecutionCoordinator.States.cs) route results through the transition graph. [CompilerService](Build/CompilerService.cs) resolves the SDK compiler provider. [ProgramRunner](Execution/ProgramRunner.cs) observes the launched process independently of build completion.

**Live discovery.** [WorkspaceMonitor](Workspace/WorkspaceMonitor.cs) watches each distinct project directory, external include directory and open folder. It batches name changes and refreshes affected loaded directories on the UI dispatcher. Switching workspaces or disposing the shell stops the previous monitor.

**Project saves.** The [loader](Workspace/ProjectWorkspaceLoader.cs) parses manifests and resolves paths. [ProjectItems](Workspace/ProjectItems.cs) handles automatic discovery and project-relative removal patterns for both the root and lazily expanded folders. Its [save operations](Workspace/ProjectWorkspaceLoader.Save.cs) validate project drafts and update membership and startup selections. Preserve the baseline checks when changing persistence. The text editor uses a byte hash while Project Properties compares the saved XML snapshot.

## Adding a service

* Use the feature folder and matching namespace. Keep one top-level type per file, including interfaces, records and enums. Keep private helpers nested when they belong to one implementation. Use a descriptive suffix for partial files.
* Name an interface for the operation its callers need. Introduce one when callers need an interchangeable implementation or a test substitute for an external dependency. A local parser or value object can remain concrete.
* Register shared services in [App.RegisterTypes](../App.axaml.cs). Use constructor injection and choose the lifetime according to state ownership. Register an existing configured instance once. Keep editor-specific state with its editor and request-specific state with its request.
* Document the contract on the interface. Use `<inheritdoc/>` when the implementation has the same behavior. Explain any additional file writes, cancellation results, thread requirements and failure conditions.
* Keep short XML elements on one line. Document primary constructor parameters, generic parameters and return values, including asynchronous results. Omit `<returns>` on constructors and `void` methods.

## Verification

Run the test project from the repository root. Regenerate [the execution diagrams](../../../docs/ide/ide-execution.md) after changing state names or transitions. The generator uses the same registrations as the runtime coordinator.

```powershell
dotnet test source/Zero.Ide.Tests/Zero.Ide.Tests.csproj
dotnet run --project source/Zero.Ide.Diagrams/Zero.Ide.Diagrams.csproj -c Release -- docs/images/ide-execution --svg
```
