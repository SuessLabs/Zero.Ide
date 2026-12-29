---
title: Custom projects, templates, and language add-ins
---

# Custom projects, templates, and language add-ins

A template add-in can be three XML files. The manifest registers the templates with Lite.Addins, the project template describes a workspace, and the file template supplies reusable text. The example below adds **Example Project** to **File > New Project…** and **Assembly module** to **File > New…**. Both choices use the same assembly source.

## Extension paths

An extension path is the address of a contribution point in the IDE's add-in registry. The host declares each path in `source/Zero.Ide/Addins/Zero.Ide.addin.xml`. Your manifest contributes a node under the matching path. The node's `id` identifies the contribution and its `file` locates the XML relative to your manifest.

| Extension path | Node | What it provides |
| --- | --- | --- |
| `/Zero/Ide/ProjectTemplates` | `ProjectTemplate` | A project choice for the Welcome Page and File menu wizard. Its `.xpt.xml` describes the startup project, manifest settings and files. |
| `/Zero/Ide/FileTemplates` | `FileTemplate` | A reusable `.xft.xml` definition. Named files appear in New File and supply suffixes to Open and Save. Project templates can reference the same definition by ID. |

The IDE reads file templates first so a project can use a `FileTemplateReference`. A missing or malformed contribution is logged and skipped. File definitions are cached for the IDE session. Restart the IDE after editing a package.

## Build a working add-in

Create the following three files together. On Windows, use `%LOCALAPPDATA%\ZeroIDE\Addins\Packages\Example.Templates\`. On other platforms, use `ZeroIDE/Addins/Packages/Example.Templates` under the .NET local application data directory.

### 1. Register both templates in Example.addin.xml

```xml
<Addin id="Example.Templates" version="1.0">
  <Dependencies>
    <Addin id="Zero.Ide" version="1.0" />
  </Dependencies>

  <Extension path="/Zero/Ide/ProjectTemplates">
    <ProjectTemplate id="Example.App" file="App.xpt.xml" />
  </Extension>

  <Extension path="/Zero/Ide/FileTemplates">
    <FileTemplate id="Example.Module" file="Module.xft.xml" />
  </Extension>
</Addin>
```

Use unique, stable IDs. To contribute only a standalone file type, keep the `FileTemplates` extension and omit the project extension and `App.xpt.xml`.

### 2. Define the reusable source in Module.xft.xml

```xml
<Template>
  <TemplateConfiguration>
    <Name>Assembly module</Name>
    <Category>Examples</Category>
    <LanguageName>ZASM</LanguageName>
    <Description>Creates a named assembly module with an entry label.</Description>
  </TemplateConfiguration>

  <TemplateFiles>
    <File name="${Name}.zasm"><![CDATA[; ${FileName} in ${ProjectName}
; Solution ${SolutionName}
start:
  ret
]]></File>
  </TemplateFiles>
</Template>
```

New File uses the suffix from the `name` attribute. Entering either `Utility` or `Utility.zasm` produces `Utility.zasm`. Each named output in `TemplateFiles` is an individual choice. An unnamed output can be used in a project by supplying a name on its reference.

For an empty file, use a self-closing element such as `<File name="${Name}.note" />`. For longer content, use `<File name="${Name}.note" src="Starter.txt" />` and ship the text file beside the XML. The `src` path is relative to the defining template.

### 3. Define the project in App.xpt.xml

```xml
<Template>
  <TemplateConfiguration>
    <Name>Example Project</Name>
    <Category>Examples</Category>
    <LanguageName>ZASM</LanguageName>
    <Description>Creates a Zero assembly project with a readme.</Description>
  </TemplateConfiguration>

  <Solution name="${SolutionName}" directory=".">
    <Project name="${ProjectName}" directory="." type="zproj">
      <Options>
        <Entry Path="src/main.zasm" />
      </Options>

      <Files>
        <FileTemplateReference TemplateID="Example.Module" name="src/main.zasm" />
        <File name="README.md"># ${ProjectName}</File>
      </Files>
    </Project>
  </Solution>
</Template>
```

`TemplateID` must match the file extension node's ID exactly. The reference overrides the output name for this project. The `Entry` path must match a generated file. The second file demonstrates inline text.

### 4. Verify both dialogs

1. Restart Zero IDE. Choose **File > New Project… > Examples > Example Project** and click **Next**.
2. Set the project name to `Demo`, the solution name to `Workspace`, and leave the project subdirectory enabled. Click **Next**. The IDE opens `Workspace.zero` with `Demo/Demo.zproj` as the startup project.
3. Right-click `Demo.zproj` in Solution Explorer and select **Add New File…**. Choose **Examples > Assembly module**, enter `Utility`, leave **Add to Demo.zproj** checked and click **Create**.
4. Verify that `Utility.zasm` opens in an editor tab and is saved in the same directory as `Demo.zproj`. Reopen the solution. The project still starts at `src/main.zasm` and lists `Utility.zasm` as a member.

The resulting project has the following structure.

```xml
<Project Version="1">
  <Entry Path="src/main.zasm" />
  <File Path="README.md" />
  <File Path="Utility.zasm" />
</Project>
```

**File > New…**, **Ctrl+N** and the toolbar's New File button open the same picker. With a project node selected, the checkbox targets that project even if another project is the startup project. Clear it, or open the picker without a selected project, for an unsaved tab. Use **Save As…** to choose its location.

Project additions create one file in the project directory. Existing files and project members are protected. Adding a file records membership in Solution Explorer. To include code in a build, reference it from the entry source as required by the language.

## Template variables and settings

| Variable in file content | New Project example | New File in Demo | Standalone draft |
| --- | --- | --- | --- |
| `${Name}` | `main` | `Utility` | `Utility` |
| `${FileName}` | `main.zasm` | `Utility.zasm` | `Utility.zasm` |
| `${ProjectName}` | `Demo` | `Demo` | `Utility` |
| `${SolutionName}` | `Workspace` | `Workspace` | `Utility` |

* When a project is opened directly, New File uses its project name for `${SolutionName}`.
* In project output paths and option attributes, `${Name}` and `${ProjectName}` use the project name. `${SolutionName}` uses the solution name. `${FileName}` is a content variable.
* Use `Name` and `Description`. Older templates can use `_Name` and `_Description`, which originated as translation markers. The plain spelling wins if both are present. File categories fall back to `LanguageName`, then `Other`.
* Use one `Project` inside `Solution` or `Combine`. Wizard settings control names and directory layout. Use `type="zproj"` with `Entry` or `type="nsisproj"` with `Startup`. The first generated file is the default entry when omitted. Option elements are written to the project manifest.
* Use relative paths with forward slashes in templates. The New File name field accepts a single filename. Absolute paths and parent traversal are rejected.

## File extensions and language support

A file template can offer a new text suffix such as `.note` in New File, Open and Save. The [project binding](ide-addins.md#project-bindings) registers a project format, its recognized source files and its compiler. Syntax highlighting, completion and Windows file associations remain separate. A file template alone does not make a source file buildable.

The wizard matches the project `type` to the registered project suffix, ignoring case and an optional leading dot. If you omit `type`, the wizard uses the default binding. When a binding is unavailable, templates that require it are skipped. The host owns the `.zero` solution format. See [solution and project files](ide-solution-and-project-files.md) for the bundled formats.

The design follows MonoDevelop's [template model](https://www.monodevelop.com/developers/articles/creating-a-simple-project-template/) and [project model](https://www.monodevelop.com/developers/articles/how-to-extend-the-project-model/). Zero uses its own extension paths and Lite.Addins. Multi-project templates and scripted post-creation actions are outside the current format.

## Syntax highlighting for language add-ins

A template supplies the initial contents of a file. To color the source as the user edits it, contribute a syntax bundle at `/Zero/Ide/Editor/Bundles`. Zero IDE uses AvaloniaEdit, a port of AvalonEdit, to apply XML Syntax Highlighting Definition (XSHD) rules. IntelliSense and compilation have their own providers.

### Why the namespace matters

The SharpDevelop team (ICSharpCode) defined `http://icsharpcode.net/sharpdevelop/syntaxdefinition/2008` as the XML namespace for XSHD version 2. The `xmlns` attribute on `SyntaxDefinition` puts the root and its unprefixed child elements in that namespace.

**Keep the namespace exactly as written, including `http://`.** It identifies the XML vocabulary. Zero IDE loads the grammar from the add-in assembly without contacting that address, so highlighting works offline. Changing `http` to `https`, adding a trailing slash, or omitting `xmlns` changes the element names that the loader sees. Zero IDE rejects a root element outside the expected namespace.

### Define a grammar

For example, save this grammar as `Note.xshd` for the `.note` files mentioned above.

```xml
<SyntaxDefinition name="Note" extensions=".note"
                  xmlns="http://icsharpcode.net/sharpdevelop/syntaxdefinition/2008">
  <Color name="Comment" foreground="#6A9955" />
  <Color name="Instruction" foreground="#569CD6" />
  <Color name="Number" foreground="#B5CEA8" />
  <RuleSet ignoreCase="true">
    <Span color="Comment" begin="//" />
    <Keywords color="Instruction">
      <Word>TODO</Word>
      <Word>DONE</Word>
    </Keywords>
    <Rule color="Number">\b\d+\b</Rule>
  </RuleSet>
</SyntaxDefinition>
```

| Element | Purpose |
| --- | --- |
| `SyntaxDefinition` | Names the grammar and lists the file extensions it describes. |
| `Color` | Defines a named style that highlighting rules can reference. |
| `RuleSet` | Groups rules and controls case sensitivity. |
| `Span` | Marks a region such as a comment or quoted string. A line comment can omit the end marker. |
| `Keywords` | Applies a single style to a group of words. |
| `Word` | Adds one literal keyword to the group. |
| `Rule` | Matches a token using a regular expression. |

### Connect the grammar to Zero IDE

1. Add `<EmbeddedResource Include="Note.xshd" />` to an `ItemGroup` in the language add-in project. Keep the grammar at the project root when the provider uses the root namespace.
2. Derive a provider from [XshdSyntaxBundle](../../source/Zero.Ide.Extensibility/Editor/XshdSyntaxBundle.cs) and pass `"Note.xshd"` and `".note"` to the base constructor. Register the provider in the manifest using the [embedded XSHD example](ide-addins.md#embedded-xshd-grammars).
3. Rebuild the add-in, restart the IDE, and open a `.note` file. Try `todo 42 // DONE`. The editor should highlight `todo` as an instruction, `42` as a number, and the entire `// DONE` suffix as a comment. Check both light and dark themes.

`XshdSyntaxBundle` loads the embedded XML, checks the namespace, runs `ConfigureSyntax`, and applies light-theme colors when requested. [EditorHighlighting](../../source/Zero.Ide/Highlighting/EditorHighlighting.cs) passes the resulting reader to AvaloniaEdit and caches the definition for each bundle and theme.

For working examples, compare [Nsis.xshd](../../source/Addins/Zero.Ide.Addins.NsisLanguage/Nsis.xshd) for scripts and headers with [Nsl.xshd](../../source/Addins/Zero.Ide.Addins.NsisLanguage/Nsl.xshd) for case-sensitive nsL files. Both use the same command lists as IntelliSense. [Zasm.xshd](../../source/Addins/Zero.Ide.Addins.ZeroLanguage/Zasm.xshd) combines embedded keywords with compiler mnemonics.

### Official XSHD references

* [AvalonEdit XSHD v2 schema (ModeV2.xsd)](https://github.com/icsharpcode/AvalonEdit/blob/master/ICSharpCode.AvalonEdit/Highlighting/Resources/ModeV2.xsd) defines the namespace, allowed elements, and attributes. Use the [raw schema](https://raw.githubusercontent.com/icsharpcode/AvalonEdit/master/ICSharpCode.AvalonEdit/Highlighting/Resources/ModeV2.xsd) for XML validation.
* [AvalonEdit V2Loader.cs](https://github.com/icsharpcode/AvalonEdit/blob/master/ICSharpCode.AvalonEdit/Highlighting/Xshd/V2Loader.cs) shows how the original SharpDevelop editor recognizes XSHD v2.
* [AvaloniaEdit V2Loader.cs](https://github.com/AvaloniaUI/AvaloniaEdit/blob/master/src/AvaloniaEdit/Highlighting/Xshd/V2Loader.cs) shows how the editor used by Zero IDE reads the grammar.

## Package templates with a compiled add-in

The bundled Zero Language example lives in `source/Addins/Zero.Ide.Addins.ZeroLanguage/`. Compare `ZeroLanguage.addin.xml` with `Templates/ZeroAsm/Console.xpt.xml` and `Templates/ZeroAsm/Console.xft.xml`. Preserve the manifest-relative paths in build and publish output, including the case of each directory.

```xml
<ItemGroup>
  <Content Include="Templates/**/*"
           CopyToOutputDirectory="PreserveNewest"
           CopyToPublishDirectory="PreserveNewest" />
</ItemGroup>
```

If a template is missing, check the installed manifest's dependency on `Zero.Ide`, the extension path, the ID in each reference, and whether the packaged XML and any `src` files are present. An old build directory may contain obsolete copies that hide a packaging error.
