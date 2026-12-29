# Zero.Ide.Extensibility

`Zero.Ide.Extensibility` is the public SDK for developing Zero IDE add-ins. It defines how the IDE and independently compiled add-ins exchange data, request services, and contribute features. An add-in author should be able to implement an extension using the SDK without referencing `Zero.Ide.dll` or accessing the IDE's internal view models.

The IDE and add-ins both reference the SDK. The SDK has no project reference to the IDE, Lite.Addins, or a language add-in. It references Avalonia because some public APIs, such as `IPropertiesPage.CreatePage()`, expose Avalonia controls.

## Getting started

1. Start with the [Build Monitor sample](../Addins/Zero.Ide.Addins.Sample/Zero.Ide.Addins.Sample.csproj). Its project references the SDK directly.
2. Choose an [Extension Point](../../docs/ide/ide-addins.md#ide-extension-points) and implement its public contract. For example, a formatter implements [ICodeFormatter](Formatting/ICodeFormatter.cs) or derives from [WhitespaceFormatter](Formatting/WhitespaceFormatter.cs).
3. Register the implementation in the add-in's `.addin.xml` manifest. The [sample manifest](../Addins/Zero.Ide.Addins.Sample/Sample.addin.xml) shows the assembly import, host dependency, and command registration.
4. Test the add-in in a compatible Zero IDE build. Check that the host discovers the registration and can instantiate the implementation.

The SDK supplies the types used at compile time. The IDE discovers contributions through Lite.Addins at runtime. Adding an SDK reference alone does not register or install an add-in.

## Where code belongs

Ask whether an independent add-in author needs the type to implement or consume a supported extension. If so, define the smallest useful public contract here. Keep ownership of the behavior with the component that performs it.

| Responsibility | Add-in SDK | Zero IDE host | Individual add-in |
| --- | --- | --- | --- |
| Project support | `IProjectBinding`, `ProjectEntry`, `ProjectFileType` | Load solutions and manifests, resolve paths, track membership | Interpret a language's startup declaration and identify buildable files |
| Compilation | `ICompilerProvider`, `ProjectBuildOptions`, `CompilerProviderResult` | Coordinate saves, builds, launches, and diagnostics | Invoke the toolchain and manage its output files |
| Project Properties | Page interfaces, context, and reusable page classes | Host tabs, validate drafts, handle conflicts, and persist project XML | Supply language-specific controls, validation, and settings |
| Formatting | `ICodeFormatter`, `CodeFormattingOptions`, `WhitespaceFormatter` | Select a provider, resolve settings, and update the editor | Declare supported extensions and apply language rules |
| Commands and panels | `IIdeCommand`, `IIdeExtensionContext`, panel interfaces, and event payloads | Discover add-ins, route commands, manage windows, and publish events | Implement commands, populate panels, and respond to events |

Reusable implementations belong in the SDK when they directly help authors implement a contract. For example, a language add-in can inherit whitespace handling from `WhitespaceFormatter` and supply only its file extension check. Similarly, `ProjectFormPage` provides reusable controls without requiring an add-in to depend on the host's docking implementation.

Keep the add-in registry, Lite.Addins extension nodes, application view models, persistence services, and build state machines in the host. Keep compiler-specific switches, language grammars, templates, and tool discovery in the relevant add-in. A utility shared only by host components can stay internal to the host.

## Recommended namespaces

The table describes a proposed organization within the existing SDK assembly. Today most contracts live in `Zero.Ide.Extensibility`. The [Dialogs](Dialogs/) and [Formatting](Formatting/) namespaces already exist. Use the namespace declared in each source file when writing an add-in against the current SDK.

Each suffix below follows `Zero.Ide.Extensibility`.

| Namespace | Public API it should contain |
| --- | --- |
| Root | Shared entry points such as `IIdeExtensionContext` and `IIdeContextAware` |
| `.Build` | Compiler contracts, project build inputs, results, and `IdeBuildCompletedEvent` |
| `.Commands` | `IIdeCommand`, `IIdeCommandService`, and `IdeCommandId` |
| `.Dialogs` | Property page contracts, project context, form helpers, and reusable page base classes |
| `.Editor` | Syntax bundles, IntelliSense queries and results, and change tracking contracts |
| `.Formatting` | Formatter interface, formatting options, and reusable whitespace formatter |
| `.Options` | Global add-in settings, options page providers, and option descriptions |
| `.Projects` | Project bindings, startup declarations, and file type descriptors |
| `.Welcome` | Welcome Page and news provider contracts and their data models |
| `.Workbench` | Add-in-facing text panels, tree items, actions, and diff models |

Prefer one public type per file and match the folder to its namespace. Keep records close to the contracts that consume them. Introduce a namespace when a public extension needs it. For example, a future debugger SDK could expose a session interface while the IDE retains the debugger window and a debugger add-in implements the session.

### Compatibility when moving types

Moving a file while retaining its declared namespace preserves the type name. Changing a public namespace changes the type identity and can break compiled add-ins. Plan such moves as SDK migrations, update consumers and examples, and test existing add-ins against the new host.

Check manifest paths as well as C# references. For example, `/Zero/Ide/TypeExtensions/Zero.Ide.Extensibility.IWelcomePageProvider` embeds the interface name. Renaming that interface requires a compatibility plan for the host and registered providers. Explicit paths such as `/Zero/Ide/CodeFormatters` can stay stable when implementation classes move, provided their manifest class names are updated.

## Distributing the SDK

Use the existing [Zero.Ide.Extensibility project](Zero.Ide.Extensibility.csproj) as the source of a NuGet package with the same name. This lets bundled add-ins use project references and third-party add-ins use a versioned package built from the same public contracts. A second project that duplicates the contracts would create another API to maintain.

To build a local package from the repository root, run the following command.

```powershell
dotnet pack source/Zero.Ide.Extensibility/Zero.Ide.Extensibility.csproj -c Release -o output/sdk-packages
```

For an external add-in, configure a NuGet source containing the package, then reference a version compatible with the target IDE. For local development, the output directory above can serve as that source. The SDK currently targets `net10.0` and depends on Avalonia. Check the package dependencies against the host when choosing a version.

### Before a public release

* Include package metadata, a package README, license information, and XML documentation for IDE tooltips.
* Publish the supported IDE, SDK, .NET, and Avalonia versions together. Distinguish the NuGet package version from the host dependency version in an add-in manifest.
* Build a sample outside this repository using only the package reference. Load it into the target IDE and verify that it uses the host's shared SDK and Avalonia assemblies. Avoid shipping duplicate copies of host-provided assemblies in the installed add-in.
* Test compatibility with previously released add-ins before changing existing interfaces, public type names, or extension paths.

Consider a separate package if there is a concrete need for an independently usable API, such as a UI-free contract library for compiler and project providers. A project template for creating add-ins could also have its own package and reference this SDK.

## Further reading

* [IDE architecture and extensibility](../../docs/ide/ide-architecture.md)
* [Add-in registration and extension points](../../docs/ide/ide-addins.md)
* [Project bindings](../../docs/ide/ide-addins--project-bindings.md)
* [Compiler providers](../../docs/ide/ide-addins--compiler-providers.md)
* [Project Properties](../../docs/ide/ide-addins--project-config.md)
* [Code formatters](../../docs/ide/ide-addins--code-formatters.md)
