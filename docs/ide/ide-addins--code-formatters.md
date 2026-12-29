# Code formatters

A code formatter supplies the text that **Edit > Format Document** puts in the active editor. Zero Assembly and NSIS share a whitespace formatter. Each language add-in chooses which file extensions it handles.

To change formatting for an existing project, open **Project Properties > Source Code > Code Formatting**, edit the settings, and save the properties tab. Open a source file, choose **Edit > Format Document**, review the changes, and save the source separately.

## Register a formatter

The [IDE manifest](../../source/Zero.Ide/Addins/Zero.Ide.addin.xml) declares the `/Zero/Ide/CodeFormatters` extension point. Add a `CodeFormatter` node to the language add-in's manifest. Reference `Zero.Ide.Extensibility` and import the `Zero.Ide.Extensibility.Formatting` namespace in the implementation.

| Manifest setting | Value |
| --- | --- |
| `Extension.path` | `/Zero/Ide/CodeFormatters` |
| `CodeFormatter.id` | A unique, stable identifier for this contribution. |
| `CodeFormatter.class` | The fully qualified name of a public `ICodeFormatter` implementation with a public parameterless constructor in an assembly imported by the add-in. |

[Format Document](../../source/Zero.Ide/ViewModels/MainWindowViewModel.Properties.cs) passes `Path.GetExtension(Editor.FileName)` to [AddinHost.GetCodeFormatter](../../source/Zero.Ide/Addins/AddinHost.cs). The host selects the first registered formatter whose `Supports` method returns true. If several providers claim the same suffix, only the first runs. If none matches, the command reports that no formatter is registered and leaves the document unchanged.

The filename determines the provider. Project membership determines which settings it receives. A standalone `.nsi` file can therefore use the NSIS formatter without an open `.nsisproj`.

## ICodeFormatter

The [ICodeFormatter interface](../../source/Zero.Ide.Extensibility/Formatting/ICodeFormatter.cs) has two synchronous methods.

```csharp
bool Supports(string extension);
string Format(string text, CodeFormattingOptions options);
```

| Method | Inputs | Return value |
| --- | --- | --- |
| `Supports` | The filename suffix including the leading dot, such as `.zasm`, or an empty string for an extensionless name. | True if the provider handles that suffix. Both bundled providers ignore case. |
| `Format` | The full editor text, including unsaved edits, and the effective formatting options. | The complete formatted document. Return the original text if nothing changes. |

The IDE replaces the editor contents only when the returned string differs. Keep file I/O and editor manipulation out of the formatter. For language-specific changes such as aligning assembly operands or indenting NSIS blocks, implement `ICodeFormatter` directly. For whitespace normalization, derive from `WhitespaceFormatter` and override `Supports`.

## CodeFormattingOptions

[CodeFormattingOptions](../../source/Zero.Ide.Extensibility/Formatting/CodeFormattingOptions.cs) is a sealed record. Its six constructor parameters have the same names as the XML attributes on a project's `Formatting` element. Place this element directly under `Project`. It applies across build configurations.

| Property | XML default | Meaning |
| --- | --- | --- |
| `int ColumnWidth` | `100` | Column guide, 20–1000. The bundled formatter leaves long lines intact. |
| `int TabWidth` | `2` | Distance between tab stops, 1–16 columns. Used to measure and rebuild leading indentation. |
| `int IndentWidth` | `2` | Editor indentation size, 1–16 columns. The bundled formatter preserves existing indentation depth. |
| `string LineEndings` | `Preserve` | Keep each existing line separator or convert it to `LF`, `CRLF`, or `CR`. Values are case-sensitive. |
| `bool Spaces` | `true` | Use spaces for indentation. False uses tabs for complete tab stops and spaces for the remainder. |
| `bool Trim` | `true` | Remove trailing spaces and tabs. The project setting also controls the editor's trim-on-save behavior. |

### Reading settings

`CodeFormattingOptions.Read(XElement? element)` accepts the `Formatting` element itself. It fills missing attributes with the defaults above. Passing null returns all defaults. The reader validates widths and line-ending names. Invalid ranges or names raise `InvalidDataException`. Direct record construction bypasses this validation.

```csharp
using System.Xml.Linq;
using Zero.Ide.Extensibility.Formatting;

var project = XElement.Load("Demo.zproj");
var settings = CodeFormattingOptions.Read(
  project.Element(CodeFormattingOptions.FormattingElement));
```

**When the project has no Formatting element**, Format Document uses the editor's indentation size for both widths, its tabs-to-spaces and trim-on-save preferences, a column width of 100, and `Preserve`. An empty `<Formatting />` explicitly selects the XML defaults instead.

## WhitespaceFormatter

[WhitespaceFormatter](../../source/Zero.Ide.Extensibility/Formatting/WhitespaceFormatter.cs) implements `Format` and leaves `Supports` abstract. For each line it performs three operations.

1. If `Trim` is true, remove trailing spaces and tabs.
2. Measure leading spaces and tabs in columns. Each tab advances to the next tab stop. Rebuild that indentation using the selected tab policy, leaving interior whitespace intact.
3. Preserve or convert the existing line separator. The formatter keeps the presence or absence of a final newline, even when the input mixes separator styles.

For example, at a tab width of four, one space followed by a tab reaches column four. With `Spaces="true"` the result is four spaces. Changing `IndentWidth` alone does not alter that calculation.

## Zero Assembly example

The [Zero Language manifest](../../source/Addins/Zero.Ide.Addins.ZeroLanguage/ZeroLanguage.addin.xml) registers [ZeroCodeFormatter](../../source/Addins/Zero.Ide.Addins.ZeroLanguage/Gui/ZeroProperties.cs) for assembly sources and headers.

```xml
<Extension path="/Zero/Ide/CodeFormatters">
  <CodeFormatter id="Zero.Whitespace"
                 class="Zero.Ide.Addins.ZeroLanguage.Gui.ZeroCodeFormatter" />
</Extension>
```

```csharp
using Zero.Ide.Extensibility.Formatting;

namespace Zero.Ide.Addins.ZeroLanguage.Gui;

public sealed class ZeroCodeFormatter : WhitespaceFormatter
{
  public override bool Supports(string extension) =>
    extension.ToLowerInvariant() is ".zasm" or ".zh" or ".zsrc";
}
```

This `Demo.zproj` expands tabs and uses LF line endings.

```xml
<Project>
  <Entry Path="main.zasm" />
  <Formatting TabWidth="4" IndentWidth="2" Spaces="true" Trim="true" LineEndings="LF" />
</Project>
```

The following C# string literals show exactly which whitespace changes. The tab between the instruction and its operands survives.

```csharp
// Before
"\tmov\teax, 1  \r\n\tret"
// After
"    mov\teax, 1\n    ret"
```

## NSIS example

The [NSIS manifest](../../source/Addins/Zero.Ide.Addins.NsisLanguage/NsisLanguage.addin.xml) registers [NsisCodeFormatter](../../source/Addins/Zero.Ide.Addins.NsisLanguage/Gui/NsisProperties.cs) for scripts, headers, and installer language files.

```xml
<Extension path="/Zero/Ide/CodeFormatters">
  <CodeFormatter id="Nsis.Whitespace"
                 class="Zero.Ide.Addins.NsisLanguage.Gui.NsisCodeFormatter" />
</Extension>
```

```csharp
using Zero.Ide.Extensibility.Formatting;

namespace Zero.Ide.Addins.NsisLanguage.Gui;

public sealed class NsisCodeFormatter : WhitespaceFormatter
{
  public override bool Supports(string extension) =>
    extension.ToLowerInvariant() is ".nsi" or ".nsh" or ".nsl";
}
```

This `Setup.nsisproj` uses tabs for complete groups of four leading columns and converts existing line breaks to CRLF.

```xml
<Project>
  <Startup>setup.nsi</Startup>
  <Formatting TabWidth="4" IndentWidth="4" Spaces="false" Trim="true" LineEndings="CRLF" />
</Project>
```

The two spaces inside the quoted message stay intact. The final line break is retained.

```csharp
// Before
"Section\n    DetailPrint \"Hello  world\"  \nSectionEnd\n"
// After
"Section\r\n\tDetailPrint \"Hello  world\"\r\nSectionEnd\r\n"
```

## Verify a new provider

* Check that the manifest's class name still matches the namespace after moving files. Restart the IDE after changing registrations.
* Test uppercase and lowercase suffixes, unrelated extensions, and files without an extension.
* Test mixed indentation, whitespace-only lines, tabs inside operands, and inputs with and without a final newline. Formatting the result a second time should leave it unchanged.
* See [ProjectPropertiesTests](../../source/Zero.Ide.Tests/Dialogs/ProjectPropertiesTests.cs) for a test that resolves both registered providers through the host.

See also [Project Properties](ide-addins--project-config.md) for the settings page and [project bindings](ide-addins--project-bindings.md) for how the IDE recognizes project files.
