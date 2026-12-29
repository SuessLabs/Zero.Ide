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

## SDK namespaces

All contracts ship in the `Zero.Ide.Extensibility` assembly. Import the namespaces for the features your add-in implements. Each public type has its own file in the matching folder.

| Namespace | Public types |
| --- | --- |
| `Zero.Ide.Extensibility` | [`IIdeContextAware`](IIdeContextAware.cs), [`IIdeExtensionContext`](IIdeExtensionContext.cs) |
| `Zero.Ide.Extensibility.Build` | [`BuildConstants`](Build/BuildConstants.cs), [`CompilerProviderResult`](Build/CompilerProviderResult.cs), [`ICompilerProvider`](Build/ICompilerProvider.cs), [`IdeBuildCompletedEvent`](Build/IdeBuildCompletedEvent.cs), [`ProjectBuildOptions`](Build/ProjectBuildOptions.cs) |
| `Zero.Ide.Extensibility.Commands` | [`IdeCommandId`](Commands/IdeCommandId.cs), [`IIdeCommand`](Commands/IIdeCommand.cs), [`IIdeCommandService`](Commands/IIdeCommandService.cs) |
| `Zero.Ide.Extensibility.Dialogs` | [`IProjectPropertiesPageProvider`](Dialogs/IProjectPropertiesPageProvider.cs), [`IPropertiesPage`](Dialogs/IPropertiesPage.cs), [`ProjectFormPage`](Dialogs/ProjectFormPage.cs), [`ProjectPropertiesContext`](Dialogs/ProjectPropertiesContext.cs), [`ProjectPropertiesPage`](Dialogs/ProjectPropertiesPage.cs), [`PropertiesPage`](Dialogs/PropertiesPage.cs), [`PropertyField`](Dialogs/PropertyField.cs), [`StartupPropertiesPage`](Dialogs/StartupPropertiesPage.cs) |
| `Zero.Ide.Extensibility.Editor` | [`EditorChangeRange`](Editor/EditorChangeRange.cs), [`EditorChangeStageActions`](Editor/EditorChangeStageActions.cs), [`EditorCompletionItem`](Editor/EditorCompletionItem.cs), [`EditorCompletionList`](Editor/EditorCompletionList.cs), [`EditorIntelliSenseQuery`](Editor/EditorIntelliSenseQuery.cs), [`EditorLineSpan`](Editor/EditorLineSpan.cs), [`IEditorChangeBaselineProvider`](Editor/IEditorChangeBaselineProvider.cs), [`IEditorChangeStageProvider`](Editor/IEditorChangeStageProvider.cs), [`IEditorIntelliSenseProvider`](Editor/IEditorIntelliSenseProvider.cs), [`IEditorSyntaxBundle`](Editor/IEditorSyntaxBundle.cs), [`XshdSyntaxBundle`](Editor/XshdSyntaxBundle.cs) |
| `Zero.Ide.Extensibility.Formatting` | [`CodeFormattingOptions`](Formatting/CodeFormattingOptions.cs), [`ICodeFormatter`](Formatting/ICodeFormatter.cs), [`WhitespaceFormatter`](Formatting/WhitespaceFormatter.cs) |
| `Zero.Ide.Extensibility.Options` | [`IAddinOptionsConsumer`](Options/IAddinOptionsConsumer.cs), [`IdeOption`](Options/IdeOption.cs), [`IOptionsPageProvider`](Options/IOptionsPageProvider.cs), [`ToolsOptionsCategory`](Options/ToolsOptionsCategory.cs) |
| `Zero.Ide.Extensibility.Projects` | [`IProjectBinding`](Projects/IProjectBinding.cs), [`ProjectEntry`](Projects/ProjectEntry.cs), [`ProjectFileType`](Projects/ProjectFileType.cs) |
| `Zero.Ide.Extensibility.Welcome` | [`IdeNewsArticle`](Welcome/IdeNewsArticle.cs), [`IdeWelcomeNews`](Welcome/IdeWelcomeNews.cs), [`IdeWelcomePage`](Welcome/IdeWelcomePage.cs), [`IWelcomeNewsProvider`](Welcome/IWelcomeNewsProvider.cs), [`IWelcomePageProvider`](Welcome/IWelcomePageProvider.cs) |
| `Zero.Ide.Extensibility.Workbench` | [`IdeDiff`](Workbench/IdeDiff.cs), [`IdeDiffRow`](Workbench/IdeDiffRow.cs), [`IdeTreeItem`](Workbench/IdeTreeItem.cs), [`IdeTreeItemAction`](Workbench/IdeTreeItemAction.cs), [`IdeTreePanelInput`](Workbench/IdeTreePanelInput.cs), [`IIdeTextPanel`](Workbench/IIdeTextPanel.cs), [`IIdeTreePanel`](Workbench/IIdeTreePanel.cs) |

Keep records close to the contracts that consume them. Introduce a namespace when a public extension needs it. For example, a future debugger SDK could expose a session interface while the IDE retains the debugger window and a debugger add-in implements the session.

### Migrating an existing add-in

This namespace change affects compiled add-ins. Update imports using the table above and rebuild against the SDK distributed with the target IDE. The project reference stays the same.

* Keep `using Zero.Ide.Extensibility;` for the shared context. Add `using Zero.Ide.Extensibility.Commands;` for commands and `using Zero.Ide.Extensibility.Workbench;` for panels and diff models.
* Import `Zero.Ide.Extensibility.Build` for `BuildConstants`, previously in `Zero.Ide.Models`. The Dialogs and Formatting namespaces are unchanged.
* Update Avalonia XML namespace declarations when a data template uses a moved type. For example, use `xmlns:sdk="using:Zero.Ide.Extensibility.Workbench"` for `sdk:IdeTreeItem`.
* Welcome Page providers must register at `/Zero/Ide/TypeExtensions/Zero.Ide.Extensibility.Welcome.IWelcomePageProvider`. This path includes the interface name. Other extension paths and provider IDs remain unchanged.

## Distributing the SDK

Use the existing [Zero.Ide.Extensibility project](Zero.Ide.Extensibility.csproj) as the source of a NuGet package with the same name. This lets bundled add-ins use project references and third-party add-ins use a versioned package built from the same public contracts. A second project that duplicates the contracts would create another API to maintain.

To build a local package from the repository root, run the following command.

```powershell
dotnet pack source/Zero.Ide.Extensibility/Zero.Ide.Extensibility.csproj -c Release -o output/sdk-packages
```

For an external add-in, configure the output directory above as a local NuGet source and keep a source for Avalonia and its dependencies available. In the add-in project, reference the package version you built. For example, if the package version is `0.5.1.48`, use the following reference.

```xml
<ItemGroup>
  <PackageReference Include="Zero.Ide.Extensibility" Version="0.5.1.48" />
</ItemGroup>
```

The package includes this README and the SDK's XML documentation alongside the `net10.0` assembly for editor tooltips. Check the package's Avalonia dependency against the target host before deployment.

### Before a public release

* Inspect the package metadata, README, license information, and XML documentation in the generated archive.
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
