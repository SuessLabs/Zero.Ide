# IDE architecture and extensibility

Zero IDE's extensibility add-in model follows:

* A small IDE host
* A public extension SDK
* Named extension points.

The add-in engine uses [DotNet.Addins](https://github.com/SuessLabs/DotNet.Addins), a hard fork from Mono.Addins.

Add-ins contribute features through those contracts rather than accessing `MainWindowViewModel` directly.

This document describes the architecture and implementation sequence;
the projects and extension points are a work-in-progress.

## Milestones

### Milestone 1

The first milestone implements the SDK, add-in discovery, the Tools command
extension point, and a docked build monitor. The other extension points below
describe planned work.

## Project structure

```text
source/
  Zero.Ide/                       # Shell and application workflows
  Zero.Ide.Extensibility/         # Public interfaces, events, and DTOs
  Zero.Ide.Addins/                # DotNet.Addins host integration
  Addins/
    Zero.Ide.Addins.Sample/
    Zero.Ide.Addins.ZeroCompiler/
```

Keep DotNet.Addins-specific registration and extension-node classes in
`Zero.Ide.Addins`. This keeps the public SDK independent of the discovery engine.
Public contracts and their associated event payloads and DTOs should reside in
`Zero.Ide.Extensibility`, allowing add-ins to reference the SDK without depending
on the IDE executable or its internal view models.

## Initial extension points

| Extension path                | Contributions                                   |
| ----------------------------- | ----------------------------------------------- |
| `/Zero/Ide/Commands`          | Commands, menu placement, shortcuts, and icons. |
| `/Zero/Ide/ToolWindows`       | Docked panels such as Git or diagnostics.       |
| `/Zero/Ide/Documents`         | Editors and viewers for additional file types.  |
| `/Zero/Ide/CompilerProviders` | Compiler implementations and supported targets. |
| `/Zero/Ide/OptionsPages`      | Pages beneath Tools > Options.                  |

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
| [DotNet.Addins](https://github.com/SuessLabs/DotNet.Addins)         | Discovery, dependencies, and extension registration. |
| Prism                                                               | Host dependency injection and view models.           |
| [Lite.StateMachine](https://github.com/SuessLabs/Lite.StateMachine) | Build and debug workflow orchestration.              |
| [Lite.EventIPC](https://github.com/SuessLabs/Lite.EventIpc)         | Notifications between the host and extensions.       |

For third-party compilers, retain `ICompilerService` as the host's orchestrator
and introduce an `ICompilerProvider` extension contract. The host remains
responsible for saving files, running workflows, and publishing toolbar status.
Providers return results and diagnostics rather than setting toolbar status
directly.

## Performance and lifecycle

Discover extension metadata at startup and instantiate implementations when
needed. Avoid eagerly resolving every extension object.

Initially, require a restart for activation changes. Defer live unloading until
extension cleanup is established.

## DotNet.Addins integration prerequisites

At the time of this review, the fork retains the `Mono.Addins` assembly name and
namespace and targets `netstandard2.0` and `net472`. Start compatibility testing
with the core library's `netstandard2.0` target against Zero IDE's .NET 10 host.
See the [core project](https://github.com/SuessLabs/DotNet.Addins/blob/develop/Mono.Addins/Mono.Addins.csproj)
and [framework targets](https://github.com/SuessLabs/DotNet.Addins/blob/develop/TargetFrameworks.props).

The build uses the fork's core and Cecil reflector projects when present under
`libs/DotNet.Addins`. A checkout without the fork uses the Mono.Addins and
Mono.Addins.CecilReflector NuGet packages at version `1.4.1`.

## Extraction order

After the sample add-in establishes the integration, extract Zero compiler
support first. Follow with optional features such as Git integration, using the
same extension contracts and host-managed workflows.
