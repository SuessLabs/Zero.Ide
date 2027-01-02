---
title: Zero IDE Add-ins
---

# Zero IDE Add-ins

Start with the [external add-in guide](external-addins.md) to create, package, and install a C# add-in with the .NET SDK.

Zero IDE makes use of the Lite.Addins library, a hard-fork of the vererable Mono.Addins, making improvements upon the legacy system.

## Add-in naming conventions

Use `Zero.Ide.Addins.{Name}{Suffix}` for specialized add-ins. Choose one suffix based on the main capability the add-in provides. The suffix is a naming convention. Lite.Addins discovers contributions through manifest extension points.

| Suffix | Primary responsibility | Example |
| --- | --- | --- |
| `Language` | Syntax highlighting, IntelliSense, and language support | `Zero.Ide.Addins.NsisLanguage` |
| `Project` | Project file format, workspace structure, and build configuration | `Zero.Ide.Addins.STM32Project` |
| `Toolchain` | Compiler, assembler, linker, or build tool integration | `Zero.Ide.Addins.ArmGccToolchain` |
| `Database` | Connections, schemas, queries, and SQL dialect support | `Zero.Ide.Addins.SQLiteDatabase` |
| `Debugger` | Debug sessions and debugger integration | `Zero.Ide.Addins.GdbDebugger` |
| `Designer` | Visual editors and design surfaces | `Zero.Ide.Addins.FormDesigner` |

Keep the folder under `source/Addins/`, project name, assembly name, root namespace, and manifest add-in ID identical. Name the manifest after the final segment, including its suffix. Use a readable display name in the Add-in Manager.

| Bundled add-in ID and project name | Manifest | Display name |
| --- | --- | --- |
| `Zero.Ide.Addins.NsisLanguage` | [NsisLanguage.addin.xml](../../source/Addins/Zero.Ide.Addins.NsisLanguage/NsisLanguage.addin.xml) | NSIS Language |
| `Zero.Ide.Addins.ZeroLanguage` | [ZeroLanguage.addin.xml](../../source/Addins/Zero.Ide.Addins.ZeroLanguage/ZeroLanguage.addin.xml) | Zero Language |

Each bundled language add-in contributes editor features, a project binding, a compiler provider, templates, and options from one assembly. Keep implementation classes descriptive, such as `NsisProjectBinding` and `ZeroCompilerProvider`. The term `Binding` identifies the project binding contract.

Separate capabilities when another project can reuse them. For example, an STM32 project could share C and C++ language services with a desktop project while selecting an ARM toolchain. A documentation project could use Markdown support with different generators. A database project could pair SQL support with a database provider. These are examples of future add-ins.

When renaming an add-in, update project references, manifest imports and class names, dependencies, and embedded resource lookups. Keep published extension IDs and settings keys stable so projects, templates, and preferences continue to work. External add-ins that depend on a renamed assembly must update their references and manifest dependencies.

## IDE Extension Points

See the [SDK namespace index](../../source/Zero.Ide.Extensibility/readme.md#sdk-namespaces) for the C# contracts behind each extension. When upgrading, [update imports and rebuild your add-in](../../source/Zero.Ide.Extensibility/readme.md#migrating-an-existing-add-in).

| Extension path                | Nodes               | Description |
| ----------------------------- | ------------------- | --------------- |
| `/Zero/Ide/Commands`          | `Command`           | [Shared IDE commands](ide-addins--commands.md) and Tools menu placement. |
| `/Zero/Ide/ProjectTemplates`  | `ProjectTemplate`   | [New Project wizard definitions](ide-addins--custom-project-and-templates.md) in `.xpt.xml` files. |
| `/Zero/Ide/FileTemplates`     | `FileTemplate`      | [New File choices and reusable project sources](ide-addins--custom-project-and-templates.md) in `.xft.xml` files. |
| `/Zero/Ide/ToolWindows`       |                     | Docked panels such as Git or diagnostics. |
| `/Zero/Ide/Documents`         |                     | Editors and viewers for additional file types. |
| `/Zero/Ide/ProjectBindings`   | `ProjectBinding`    | [Project formats, editor file types, compiler routing and launch capabilities](ide-addins--project-bindings.md) through `IProjectBinding`. |
| `/Zero/Ide/CompilerProviders` | `CompilerProvider`  | [Compilation and artifact cleanup](ide-addins--compiler-providers.md) through `ICompilerProvider`. |
| `/Zero/Ide/TextEditorExtensions` | `Class`          | Editor completion and hover help through `IEditorIntelliSenseProvider`. |
| `/Zero/Ide/Editor/Bundles`    | `Bundle`            | Syntax highlighting through `IEditorSyntaxBundle`. |
| `/Zero/Ide/TypeExtensions/Zero.Ide.Extensibility.Welcome.IWelcomePageProvider` | `Type` | Welcome Page content through `IWelcomePageProvider`. |
| `/Zero/Ide/OptionsPages`      | `OptionsPage`       | Pages beneath Tools > Options through `IOptionsPageProvider`. |
| `/Zero/Ide/ProjectProperties` | `Page` | [Docked project pages](ide-addins--project-config.md) through `IProjectPropertiesPageProvider`. |
| `/Zero/Ide/CodeFormatters` | `CodeFormatter` | [Format Document providers](ide-addins--code-formatters.md) through `ICodeFormatter`. |
| `/Zero/Ide/WelcomePage/NewsProviders` | `Provider`  | News headlines supplied through `IWelcomeNewsProvider`. |
| `/Zero/Ide/StatusBar/Left`    | `Item`              | Avalonia controls alongside IDE activity messages. |
| `/Zero/Ide/StatusBar/Right`   | `Item`              | Right-aligned Avalonia controls such as Pomodoro. |

## `/Zero/Ide/Commands` (Command)

Register Tools menu actions at `/Zero/Ide/Commands`. See [Shared IDE commands](ide-addins--commands.md) for manifest examples, status bar controls, keyboard bindings, and the full list of command IDs.

## Project bindings

See the [project binding guide](ide-addins--project-bindings.md) for the full `IProjectBinding` reference, registration rules, and a custom binding example.

A compiled add-in implements `IProjectBinding` from `Zero.Ide.Extensibility.Projects` and registers it under `/Zero/Ide/ProjectBindings`. A binding describes one project format and selects a compiler by its registered ID. The IDE owns the `.zero` solution format, XML loading, relative path resolution and shared `File` membership.

The Zero Language manifest pairs these contributions.

```xml
<Extension path="/Zero/Ide/ProjectBindings">
  <ProjectBinding id="Zero.Ide.Project.ZeroCompiler"
                  class="Zero.Ide.Addins.ZeroLanguage.ZeroProjectBinding" />
</Extension>
<Extension path="/Zero/Ide/CompilerProviders">
  <CompilerProvider id="Zero.Ide.Compiler.Zero"
                    class="Zero.Ide.Addins.ZeroLanguage.ZeroCompilerProvider" />
</Extension>
```

| Binding | Project | Startup declaration | Build input | Other recognized files |
| --- | --- | --- | --- | --- |
| `ZeroProjectBinding` | `.zproj` | `Entry` with an optional `Point` and separate `IncludeDirectory` elements | `.zasm` | `.zh`, `.zsrc` |
| `NsisProjectBinding` | `.nsisproj` | `Startup` with a `Path` attribute or script name as text | `.nsi` | `.nsh`, `.nsl` |

To register another language, implement these members in the add-in.

* `ProjectExtension` and `EntryElement` identify the project filename suffix and the entry element generated by New Project. `ReadEntry` validates the XML and returns a `ProjectEntry` containing a relative path, optional label and optional include directories.
* `FileTypes` lists `ProjectFileType` values. Mark only compiler inputs as `Buildable`. The editor can recognize a header without allowing it to be built. A Zero project can name a `.zsrc` entry, but the bundled compiler currently builds only `.zasm`.
* `CompilerId` must match a `CompilerProvider` node. Use `IsDefault` for the default template format. `OptionsKey` selects an add-in options section with a `Path` setting. Leave it null to inherit the default project binding’s compiler settings.
* `SupportsDebugging` enables the debugger for the binding. `RunsInstaller` selects the installer launcher. Both default to false.

The IDE indexes bindings once per registry. Suffix matching ignores case. Each project extension and build input must have a unique owner. A conflicting binding is logged and skipped. Restart after changing a registration.

## Compiler providers

See the [compiler provider guide](ide-addins--compiler-providers.md) for the interface contract and Zero Assembly and NSIS examples.

`ICompilerService` resolves the binding for the saved entry file before building or cleaning. Unsupported inputs are rejected before a compiler runs. The state machine saves documents, publishes status events and selects the launcher. A compiler add-in implements `ICompilerProvider` for compilation and artifact cleanup, including the project overload for builds with project options.

## Tools > Options Pages

Register an `IOptionsPageProvider` under `/Zero/Ide/OptionsPages` and match its `Key` to the project binding’s `OptionsKey`. The Zero Language add-in uses this registration.

```xml
<Extension path="/Zero/Ide/OptionsPages">
  <OptionsPage id="Zero.Ide.Options.ZeroCompiler" class="Zero.Ide.Addins.ZeroLanguage.ZeroCompilerOptions" />
</Extension>
```

### Option Categories

Use `ToolsOptionsCategory` from `Zero.Ide.Extensibility.Options` for a standard parent. For example, language add-ins can contribute settings for a compiler, interpreter, or scripting tool.

```csharp
public string ParentCategory => ToolsOptionsCategory.Languages;
```

| Parent constant | Key | Display title |
| --- | --- | --- |
| `ToolsOptionsCategory.Environment` | `environment` | Environment |
| `ToolsOptionsCategory.Projects` | `projects` | Projects |
| `ToolsOptionsCategory.TextEditor` | `editor` | Text Editor |
| `ToolsOptionsCategory.Languages` | `languages` | Languages |
| `ToolsOptionsCategory.Debugging` | `debugging` | Debugging |
| `ToolsOptionsCategory.VersionControl` | `version-control` | Version Control |
| `ToolsOptionsCategory.Other` | `other` | Other |

The dialog displays populated standard categories in the order above. Set `ParentCategory` to a custom title to create another group, or leave it null for a standalone page. Within each group, add-in pages follow built-in pages and sort by ascending `Order`.

Keep the page's `Key` stable when changing its title or parent. Existing profiles and shortcuts use that key. Older add-ins and shortcuts that reference the `Compilers` parent resolve to Languages. To open the Languages overview, call `context.Commands.Execute(IdeCommandId.Options, ToolsOptionsCategory.Languages)`.

#### Language settings

* Zero Language provides **Tools > Options > Languages > Zero Compiler**. Its `Path` field uses `FilePatterns` for executable selection. The IDE reads older `[Compiler]` settings until Apply or OK writes `[Addin.Compiler]`. The new section takes precedence even when the path is cleared.
* NSIS provides **Tools > Options > Languages > NSIS** and uses `BrowseFolder` to select the directory containing `makensis.exe` and saves the path under `[Addin.NSIS]`.
* Use `IdeOption.DefaultValue` for an empty field and `IProjectBinding.DefaultCompilerPath` for builds before the user opens Options. Zero Language looks for the CLI in the sibling `bin` directory in both cases. Return a validation message from `Validate` to prevent saving an invalid draft.

### Editor extensions and syntax bundles

The editor extension paths follow MonoDevelop's naming under `/Zero/Ide/`.
The Zero Language add-in registers IntelliSense for `.zasm` and `.zh` with a `Class` node
under `/Zero/Ide/TextEditorExtensions`. It registers an XSHD syntax bundle for
`.zasm` and `.zh` with a `Bundle` node under `/Zero/Ide/Editor/Bundles`.
Both node types identify a provider using the `class` attribute. To select a
provider by MIME type, add `mimeTypes="text/x-zasm"` to its `Class` or `Bundle`
node. Use a comma-separated list for multiple types. Register the filename
patterns under `/Zero/Ide/Core/MimeTypes`. The editor resolves the full filename
against those patterns. Set `baseType="text/x-zasm"` on a `MimeType` to inherit
providers from that parent. Without a `baseType`, MIME IDs ending in `+xml`
default to `application/xml`. Other types with `isText="true"` default to
`text/plain`. Parent types can be declared without filename patterns.
For each feature, the editor checks the matched MIME type, then its parents
from nearest to farthest, then the provider's `FileExtensions`.
The editor loads the syntax bundle's definition for the current theme.

#### Embedded XSHD grammars

See [Syntax highlighting for language add-ins](ide-addins--custom-project-and-templates.md#syntax-highlighting-for-language-add-ins) for the XSHD namespace, a sample grammar, and the official schema and loader references.

Derive a highlighting provider from `Zero.Ide.Extensibility.Editor.XshdSyntaxBundle`. Keep the grammar in the add-in and include it as an embedded resource in its project.

```xml
<ItemGroup>
  <EmbeddedResource Include="Example.xshd" />
</ItemGroup>
```

Place `Example.xshd` at the project root and use the project root namespace for the provider. The loader resolves the resource relative to the provider's namespace.

```xml
<SyntaxDefinition name="Example" extensions=".example"
                  xmlns="http://icsharpcode.net/sharpdevelop/syntaxdefinition/2008">
  <Color name="Instruction" foreground="#569CD6" />
  <RuleSet ignoreCase="true">
    <Keywords color="Instruction" />
  </RuleSet>
</SyntaxDefinition>
```

```csharp
using System.Xml.Linq;
using Zero.Ide.Extensibility.Editor;

namespace Zero.Ide.Addins.ExampleLanguage;

public sealed class ExampleHighlighting() : XshdSyntaxBundle("Example.xshd", ".example")
{
  protected override void ConfigureSyntax(XElement syntax) =>
    AddKeywords(syntax, "Instruction", ["print", "return"]);
}
```

Register the provider in the add-in manifest.

```xml
<Extension path="/Zero/Ide/Editor/Bundles">
  <Bundle id="Zero.Ide.Highlighting.Example"
          class="Zero.Ide.Addins.ExampleLanguage.ExampleHighlighting" />
</Extension>
```

`ConfigureSyntax` is optional for static grammars. `AddKeywords` requires exactly one matching keyword group and skips duplicates according to the enclosing rule set's `ignoreCase` attribute. The embedded colors supply the dark theme. Override `GetLightForeground` for custom light colors and delegate other names to the base method. The IDE caches the resulting highlighting definition per bundle and theme.

| Grammar | Files | Keyword source |
| --- | --- | --- |
| [Nsis.xshd](../../source/Addins/Zero.Ide.Addins.NsisLanguage/Nsis.xshd) | `.nsi`, `.nsh` | MakeNSIS signatures from `Commands.txt` |
| [Nsl.xshd](../../source/Addins/Zero.Ide.Addins.NsisLanguage/Nsl.xshd) | `.nsl` | Case-sensitive nsL keywords and NSIS instructions |
| [Zasm.xshd](../../source/Addins/Zero.Ide.Addins.ZeroLanguage/Zasm.xshd) | `.zasm`, `.zh` | Embedded keywords and compiler mnemonics |

The NSIS add-in shares `NsisInstructions` between its highlighting and IntelliSense providers. Manifests referencing the former combined classes should use `NsisHighlighting` or `NslHighlighting` for bundles and `NsisIntelliSenseProvider` or `NslIntelliSenseProvider` for completions.

#### ZASM completion

ZASM operand suggestions use the document's `#TARGET` directive and the
instruction's operand position. A file without a directive can use the selected
startup project's entry source. With neither directive, suggestions use the
assembler's Windows x86 default.

## Status bar

Each `Item` class is a public Avalonia `Control` with a parameterless constructor. The IDE creates a control per window on the UI thread. Release timers and subscriptions when the control detaches from the visual tree.

The IDE positions the control's `ContextMenu` above the item, aligning the left edge in the left region and the right edge in the right region. Assign the menu directly to the control during construction or initialization. The add-in decides what a click does. For example, Pomodoro calls `ContextMenu.Open(this)` on left-click, while a different button could open a dialog or activate a docked panel.

Implement `IIdeContextAware` when a status bar item needs IDE services. The IDE calls `Initialize(IIdeExtensionContext context)` once on the UI thread before positioning the menu and attaching the control. The context is shared with Tools commands in the same window.

```csharp
public sealed class OutputButton : Button, IIdeContextAware
{
  public void Initialize(IIdeExtensionContext context)
  {
    Content = "Output";
    Click += (_, _) => context.ShowTextPanel("Example.Output", "Output");
  }
}
```

### Sample

```xml
<Extension path="/Zero/Ide/StatusBar/Right">
  <Item id="Zero.Ide.Pomodoro" class="Zero.Ide.Addins.Pomodoro.PomodoroView" />
</Extension>
```

Status bar controls can implement `IAddinOptionsConsumer`. Set `OptionsKey` to the options page's `Key`. The IDE calls `ApplyOptions` when the control attaches and whenever settings are saved.

Use **Tools > Options > Environment > Pomodoro** to configure focus, short break, and long break durations. The defaults are 25, 5, and 15 minutes respectively. Enter whole minutes from 1 to 1,440. Choose **Reset** to restore the recommended durations in the three fields. **Apply** and **OK** update the menu immediately. New durations take effect on the next session, leaving running and paused countdowns unchanged.

Click the tomato or its label to start a focus session or break. The label shows minutes and seconds remaining. **Pause** freezes the countdown and changes to **Resume**. **Stop** and natural expiry return the label to **Pomodoro**.

## Similar Examples

Please see the [MonoDevelop Zero Assembly Add-in XML](ide-addins--monodevelop-zasm.md) for a legacy example.

See the [Zero IDE Welcome Page provider example](ide-addins--monodevelop-welcomepage.md) for the converted Welcome Page registration.
