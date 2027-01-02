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

* [X] Milestone 1
* [ ] Milestone 2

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

## IDE Extensibility Structure

The [Zero.Ide.Extensibility SDK](../../source/Zero.Ide.Extensibility/readme.md#sdk-namespaces) groups public add-in contracts by feature within one assembly. The root namespace exposes `IIdeExtensionContext` and `IIdeContextAware`.

```text
                  Zero.Ide.Extensibility
                     Public Add-in SDK
                            ▲
                            │
          ┌─────────────────┼─────────────────┐
          │                 │                 │
       Zero.Ide       Built-in Add-ins   Third-party Add-ins
          │                 │
          │          ┌──────┴──────┐
          │          │             │
          │     ZeroLanguage  NsisLanguage
          │
     Add-in Host
     IDE Services
     Docking
     ViewModels
     Views
```

## Project structure

The standalone checkout uses `source/Zero.Ide.slnx`. Compiler and debugger
projects are referenced from the pinned `libs/Zero.Language` submodule.
Lite.Addins is maintained independently under `libs/Lite.Addins`.
The IDE version and its PR merge automation belong to this repository.

```text
source/
  Zero.Ide/                       # Shell and application workflows
    Addins/                       # Lite.Addins host integration
  Zero.Ide.Extensibility/         # Public interfaces, events, and DTOs
  Addins/
    Zero.Ide.Addins.Git/
    Zero.Ide.Addins.NsisLanguage/
    Zero.Ide.Addins.Pomodoro/
    Zero.Ide.Addins.Sample/
    Zero.Ide.Addins.WelcomeNews/
    Zero.Ide.Addins.ZeroLanguage/
```

The `Zero.Ide/Addins` folder holds the shell's Lite.Addins registration,
extension nodes, and root manifest. The public SDK is independent of the
discovery engine.
Public contracts and their associated event payloads and DTOs should reside in
`Zero.Ide.Extensibility`, allowing add-ins to reference the SDK without depending
on the IDE executable or its internal view models.

## Zero Project and Solution Files

[Solution and Project Files](ide-solution-and-project-files.md)

## Add-ins

[Zero IDE Add-ins](ide-addins.md) · [Naming conventions](ide-addins.md#add-in-naming-conventions) · [Shared IDE commands](ide-addins--commands.md)

## Stored Data

See, [Cached Files](ide-cached-files.md) for more information about data created and stored.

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

The DebugAddins configuration references the fork's core and setup projects under
`libs/Lite.Addins`. Lite.Addins reads add-in metadata with `System.Reflection.Metadata`.
Initialize the submodule before building.

```shell
git submodule update --init --recursive
```

## Built In Add-ins

### Zero Language Add-in

`Zero.Ide.Addins.ZeroLanguage` provides the default Zero project binding, compiler, templates, and ZASM editor services.

### NSIS Language Add-in

`Zero.Ide.Addins.NsisLanguage` provides NSIS projects, installer compilation, templates, and editor services for scripts, headers, and assembler files.

### Git Add-in

* The right side of the status bar shows the selected project's Git branch, changed file count beside a pencil, and commits behind (↓) and ahead (↑). Selecting a project file uses its owning project. Otherwise the indicator follows the open solution or folder. It hides when no Git workspace is active.
* A file with both staged and unstaged edits counts once. Untracked files count too. Commit counts use locally available upstream information without fetching. Dashes indicate that no comparison is available.
* **Tools > Options > Version Control > Git** controls the three statistics independently. Clearing all three hides the item. **Text Editor > Change Tracking** controls editor margins separately.
* The bundled Git add-in adds **Tools > Git**, which shows the open workspace's branch and a tree with Staged and Unstaged sections.
* Untracked files appear under Unstaged. Double-click a file to open a read-only, side-by-side diff in a docked editor tab.
* Staged diffs compare HEAD with the index, and unstaged diffs compare the index with the working tree.
* Right-click a file to Stage or Unstage it.
* Enter a commit message and click **Commit** to commit staged files. A successful commit clears the message.
* The Git panel and editor margins share a filesystem watcher per working tree. Linked worktrees may need an additional watch for metadata outside their root. The add-in combines bursts of writes and publishes a local Lite.EventIPC notification for the affected repository.
* The panel follows working tree, index, and branch changes. Editor margins refresh their comparison text on index or HEAD changes, including external commits. Typing uses the editor's local change tracking.
* Opening **Tools > Git** also refreshes the panel manually.
* The add-in uses the Git executable on the system PATH.
