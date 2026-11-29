# IDE architecture and extensibility

Zero IDE's extensibility add-in model follows:

* A small IDE host
* A public extension SDK
* Named extension points.

The add-in engine uses [DotNet.Addins](https://github.com/SuessLabs/DotNet.Addins), a hard fork from Mono.Addins.

Add-ins contribute features through those contracts rather than accessing `MainWindowViewModel` directly.

This document describes the proposed architecture and implementation sequence;
the projects and extension points below are not yet implemented.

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

## First milestone

Create one sample add-in that:

1. Adds a command to the Tools menu.
2. Opens a docked panel.
3. Receives build notifications through Lite.EventIPC.
4. Disposes its event subscriptions and contributed UI registrations when it is
   deactivated or the IDE closes.

This proves discovery, activation, UI integration, and subscription cleanup
before existing features are moved into add-ins.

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

The checkout inspected on November 29, 2026 contained the `.gitmodules` entry
for `libs/DotNet.Addins`, but no populated submodule directory or registered
gitlink. Complete the submodule setup before referencing its projects.

## Extraction order

After the sample add-in establishes the integration, extract Zero compiler
support first. Follow with optional features such as Git integration, using the
same extension contracts and host-managed workflows.
