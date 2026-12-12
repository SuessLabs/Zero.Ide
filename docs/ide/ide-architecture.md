---
title: IDE Architecture and Extensibility
---

# IDE Architecture and Extensibility

## Introduction

Zero IDE's extensibility add-in model follows:

* A small IDE host
* A public extension SDK
* Named extension points.

The add-in engine uses [Lite.Addins](https://github.com/SuessLabs/Lite.Addins), a hard fork from Mono.Addins.

Add-ins contribute features through those contracts rather than accessing `MainWindowViewModel` directly.

This document describes the architecture and implementation sequence;
the projects and extension points are a work-in-progress.

## Milestones

### Milestone 1

The IDE implements the SDK, add-in discovery, Tools commands, the docked build
monitor, and a compiler provider extension point. The remaining extension points
describe planned work.

### Milestone 2

3rd-party SDK support, stronger add-in support, intellisense, signed executables, and more.

### Milestone vNext

The future milestone aims for the following features, but have not been placed yet.

* Load 3rd-Party project/solution files
  * [SLNX](https://learn.microsoft.com/en-us/visualstudio/extensibility/internals/solution-dot-slnx-file?view=visualstudio)

## Project structure

The standalone checkout uses `source/Zero.Ide.slnx`. Compiler and debugger
projects are referenced from the pinned `libs/ZeroCompiler` submodule.
Lite.Addins is maintained independently under `libs/Lite.Addins`.
The IDE version and its PR merge automation belong to this repository.

```text
source/
  Zero.Ide/                       # Shell and application workflows
  Zero.Ide.Extensibility/         # Public interfaces, events, and DTOs
  Zero.Ide.Addins/                # Lite.Addins host integration
  Addins/
    Zero.Ide.Addins.Sample/
    Zero.Ide.Addins.ZeroCompiler/
    Zero.Ide.Addins.Git/
```

Keep Lite.Addins-specific registration and extension-node classes in
`Zero.Ide.Addins`. This keeps the public SDK independent of the discovery engine.
Public contracts and their associated event payloads and DTOs should reside in
`Zero.Ide.Extensibility`, allowing add-ins to reference the SDK without depending
on the IDE executable or its internal view models.

## Zero Project and Solution Files

[Solution and Project Files](ide-solution-and-project-files.md)

## Add-ins

### IDE Extension Points

| Extension path                | Nodes              | Description                                                                                                      |
| ----------------------------- | ------------------ | ---------------------------------------------------------------------------------------------------------------- |
| `/Zero/Ide/Commands`          | `Command`          | Commands, menu placement, shortcuts, and icons.                                                                  |
| `/Zero/Ide/ToolWindows`       |                    | Docked panels such as Git or diagnostics.                                                                        |
| `/Zero/Ide/Documents`         |                    | Editors and viewers for additional file types.                                                                   |
| `/Zero/Ide/CompilerProviders` | `CompilerProvider` | Custom compiler provider (_i.e. Zero, GCC, etc._). Compilation and artifact cleanup through `ICompilerProvider`. |
| `/Zero/Ide/OptionsPages`      |                    | Pages beneath Tools > Options.                                                                                   |

### `/Zero/Ide/Commands` (Command)

Commands, menu placement, shortcuts, and icons.

### `/Zero/Ide/CompilerProviders` (CompilerProvider)

* Extension: `/Zero/Ide/CompilerProviders`

The interface `ICompilerService` resolves the bundled Zero provider from
`/Zero/Ide/CompilerProviders` using the extension ID `Zero.Ide.Compiler.Zero`.
The provider invokes the executable configured in **Tools > Options > Compiler**
and manages the existing `.zeroide` artifacts, including debugger maps.
The IDE keeps responsibility for saving files, publishing toolbar status, and
launching or debugging the output. Provider selection is fixed to Zero in this
milestone.

## First Milestone

Open **Tools > Build Monitor** in a rebuilt IDE, then build a ZASM file. The
docked panel shows the latest compiler attempt and its output. It begins
observing builds the first time the command runs. Closing the panel hides it.
Reopening it restores the same panel, and closing the IDE disposes the
subscription.

To author another command, follow the sample under
`source/Addins/Zero.Ide.Addins.Sample`. Reference `Zero.Ide.Extensibility`,
implement `IIdeCommand`, and declare the command under `/Zero/Ide/Commands`
in an add-in manifest. The manifest depends on the `Zero.Ide` add-in root
at version `1.0`. Put the manifest and its compiled assembly in a package
folder under the current user's local application data directory at
`ZeroIDE/Addins/Packages`, and restart the IDE. The host supplies a text panel
and build completion callbacks on the UI thread through `IIdeExtensionContext`.

## Responsibilities

| Component                                                           | Responsibility                                       |
| ------------------------------------------------------------------- | ---------------------------------------------------- |
| [Lite.Addins](https://github.com/SuessLabs/Lite.Addins)         | Discovery, dependencies, and extension registration. |
| Prism                                                               | Host dependency injection and view models.           |
| [Lite.StateMachine](https://github.com/SuessLabs/Lite.StateMachine) | Build and debug workflow orchestration.              |
| [Lite.EventIPC](https://github.com/SuessLabs/Lite.EventIpc)         | Notifications between the host and extensions.       |

## Performance and lifecycle

Discover extension metadata at startup and instantiate implementations when
needed. Avoid eagerly resolving every extension object.

Initially, require a restart for activation changes. Defer live unloading until
extension cleanup is established.

## Lite.Addins integration prerequisites

The fork uses the `Lite.Addins` assembly name and namespace and targets `net10.0`,
matching Zero IDE's .NET 10 host.
See the [core project](https://github.com/SuessLabs/Lite.Addins/blob/develop/Lite.Addins/Lite.Addins.csproj)
and [framework targets](https://github.com/SuessLabs/Lite.Addins/blob/develop/TargetFrameworks.props).

The build references the fork's core and Cecil reflector projects under
`libs/Lite.Addins`. Initialize the submodule before building:

```shell
git submodule update --init --recursive
```

## Built In Add-ins

### Zero Compiler Add-in

Zero compiler support ships as the default add-in.

### Git Add-in

* The bundled Git add-in adds **Tools > Git**, which shows the open workspace's branch and a tree with Staged and Unstaged sections.
* Untracked files appear under Unstaged. Double-click a file to open a read-only, side-by-side diff in a docked editor tab.
* Staged diffs compare HEAD with the index, and unstaged diffs compare the index with the working tree.
* Right-click a file to Stage or Unstage it.
* Enter a commit message and click **Commit** to commit staged files. A successful commit clears the message.
* The panel refreshes after staging, unstaging, or committing, when the workspace changes, or when the command is used again.
* The add-in uses the Git executable on the system PATH.
