---
title: Zero IDE Add-ins
---

# Zero IDE Add-ins

Zero IDE makes use of the Lite.Addins library, a hard-fork of the vererable Mono.Addins, making improvements upon the legacy system.

## IDE Extension Points

| Extension path                | Nodes              | Description                                                                                                      |
| ----------------------------- | ------------------ | ---------------------------------------------------------------------------------------------------------------- |
| `/Zero/Ide/ProjectTemplates` | `ProjectTemplate` | [New Project wizard definitions](ide-addins--project-templates.md) in `.xpt.xml` files. |
| `/Zero/Ide/FileTemplates` | `FileTemplate` | [New File choices and reusable project sources](ide-addins--project-templates.md) in `.xft.xml` files. |
| `/Zero/Ide/Commands`          | `Command`          | Commands, menu placement, shortcuts, and icons.                                                                  |
| `/Zero/Ide/ToolWindows`       |                    | Docked panels such as Git or diagnostics.                                                                        |
| `/Zero/Ide/Documents`         |                    | Editors and viewers for additional file types.                                                                   |
| `/Zero/Ide/CompilerProviders` | `CompilerProvider` | Custom compiler provider (_i.e. Zero, GCC, etc._). Compilation and artifact cleanup through `ICompilerProvider`. |
| `/Zero/Ide/TextEditorExtensions` | `Class` | Editor completion and hover help through `IEditorIntelliSenseProvider`. |
| `/Zero/Ide/Editor/Bundles` | `Bundle` | Syntax highlighting through `IEditorSyntaxBundle`. |
| `/Zero/Ide/TypeExtensions/Zero.Ide.Extensibility.IWelcomePageProvider` | `Type` | Welcome Page content through `IWelcomePageProvider`. |
| `/Zero/Ide/OptionsPages` | `OptionsPage` | Pages beneath Tools > Options through `IOptionsPageProvider`. |
| `/Zero/Ide/WelcomePage/NewsProviders` | `Provider` | News headlines supplied through `IWelcomeNewsProvider`. |

## `/Zero/Ide/Commands` (Command)

Commands, menu placement, shortcuts, and icons.

## `/Zero/Ide/CompilerProviders` (CompilerProvider)

* Extension: `/Zero/Ide/CompilerProviders`

The interface `ICompilerService` resolves the bundled Zero provider from
`/Zero/Ide/CompilerProviders` using the extension ID `Zero.Ide.Compiler.Zero`.
The provider invokes the executable configured in **Tools > Options > Compiler**
and manages the existing `.zeroide` artifacts, including debugger maps.
The IDE keeps responsibility for saving files, publishing toolbar status, and
launching or debugging the output. Provider selection is fixed to Zero in this
milestone.

### Editor extensions and syntax bundles

The editor extension paths follow MonoDevelop's naming under `/Zero/Ide/`.
The ZeroCompiler add-in registers IntelliSense for `.zasm` and `.zh` with a `Class` node
under `/Zero/Ide/TextEditorExtensions`. It registers an XSHD syntax bundle for
`.zasm` and `.zh` with a `Bundle` node under `/Zero/Ide/Editor/Bundles`.
Both node types identify a provider using the `class` attribute. Zero IDE
selects providers by file extension and loads the bundle's definition for the
current theme.

ZASM operand suggestions use the document's `#TARGET` directive and the
instruction's operand position. A file without a directive can use the selected
startup project's entry source. With neither directive, suggestions use the
assembler's Windows x86 default.

## Similar Examples

Please see the [MonoDevelop Zero Assembly Add-in XML](ide-addins--monodevelop-zasm.md) for a legacy example.

See the [Zero IDE Welcome Page provider example](ide-addins--monodevelop-welcomepage.md) for the converted Welcome Page registration.
