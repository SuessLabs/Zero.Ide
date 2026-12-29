# Project Properties and build configurations

## Solution Explorer

* **Right-click** the project and choose **Open in File Explorer** to locate the project file on disk.
* **Double-click** a `.zproj` or `.nsisproj` name in Solution Explorer to edit the project XML with syntax highlighting.

Right-click a project in Solution Explorer and choose **Project Properties**. Each project has one document tab. Dock it beside a source editor or float it while testing a build. Use the category tree on the left and drag the divider to resize it.

### Automatic file discovery

Solution Explorer discovers files and folders under each project file's directory. When another program creates, renames, moves or deletes an item, the tree updates automatically. Expand a folder to load its contents. On a filesystem that does not support change notifications, use **Refresh**.

Live updates affect the tree only. Open editor drafts and project XML stay unchanged. If you move a startup file or an explicitly linked source outside the IDE, update its path in the project. Use **Refresh** after editing the project XML in another program.

Projects sharing a directory discover the same files unless their exclusions differ. Empty folders, dotfiles, assets, `bin` and `obj` are visible by default. Registered project and solution manifests are workspace metadata. Directory links are displayed without following them recursively.

Double-click the project and add an `ItemGroup` directly inside `Project` to hide items. Save the XML to refresh the tree.

```xml
<ItemGroup>
  <Compile Remove="src\obsolete.zasm" />
  <None Remove="bin\**;obj\**;**\*.tmp" />
  <Content Remove="assets/private/**/*" />
  <Folder Remove="scratch" />
</ItemGroup>
```

* Paths are relative to the project. Either slash works. Separate patterns with `;` and write a literal semicolon as `%3B`.
* Use `*` for any characters within a name, `?` for one character and `**` for zero or more directories. Removing a folder hides its descendants.
* The IDE recognizes unconditional `Remove` attributes on `Compile`, `None`, `Content`, `EmbeddedResource`, `Folder` and `File`. All affect tree visibility regardless of extension. The IDE does not evaluate MSBuild imports, properties or conditions.
* **Remove from Project** writes a `None Remove` rule for a local item and keeps it on disk. **Delete** removes the physical item. For a supported source, **Add Existing Files** can undo an exact file exclusion. Edit the XML to undo a folder or wildcard exclusion.
* Keep `Entry` for Zero Assembly or `Startup` for NSIS. Discovery and visibility do not change the compiler entry point or compiler include paths. Existing `File` and `Folder` declarations still work. Use `<File Path="../shared/helpers.nsh" />` to link an external file.

### Saving with both tabs open

Saving either tab refreshes the other tab when it has no unsaved changes. Saving XML for a loaded project also validates the manifest and updates Solution Explorer and the available build configurations. The properties tab keeps its selected page and configuration when they still exist.

If _both tabs_ have unsaved edits, **Save** and **Save All** leave both drafts and the project file intact. To keep both sets of changes, copy the XML draft elsewhere, close its tab and discard that draft, then save Project Properties. Reopen the XML and apply the remaining edits to the updated file.

## Recommended layout

Keep the two selectors independent. **Edit configuration** in the tab chooses the values to edit. The toolbar chooses what to build for the startup project. This lets you compare Release settings while still building Debug. The heading shows the current scope. Choose the startup project in Solution Explorer and the startup file in Application.

| Category | Page | Scope and purpose |
| --- | --- | --- |
| Application | General | All configurations. Select the project-relative startup source. Zero's executable target comes from `#TARGET`. NSIS produces a Windows installer with the script's `OutFile`. |
| Application | Package | All configurations. Title, package version, authors, description, copyright, project URL and icon. These describe the project and do not generate installer resources. |
| Build | General | Per configuration. Arguments and working directory for Run Without Debugging. Relative directories start at the project directory. Zero also supports one environment variable per line. |
| Build | Compiler | Zero shares an entry label and ordered include directories across builds. NSIS accepts per-configuration definitions and a warnings-as-errors switch. |
| Build | Configurations | Add or remove named configurations. Debug and Release are built in. |
| Build | Output | Zero only, per configuration. Executable stem and optional subfolder under the configuration output directory. |
| Packages | Dependencies | A shared list of external libraries and versions for reference. No package restore occurs. |
| Source Code | Code Formatting | Shared column guide, tab and indent widths, line endings, indentation style and whitespace trimming. |
| Source Code | Standard Header | Shared text for new project sources. Include language comment markers and use `{FileName}` for the new file name. |
| Debug | Symbols | Zero only, per configuration. Generate a debug map on regular builds. |

For a new project type, put identification and target information under Application, switches that change the produced binary under Build, and debugger behavior under Debug. Hide unsupported pages. Add a new category only when several related settings need a home. Keep machine-specific compiler paths in **Tools > Options**.

This layout draws on [Visual Studio project properties](https://learn.microsoft.com/en-us/visualstudio/ide/managing-project-and-solution-properties?view=vs-2022). The page extension serves the same purpose as MonoDevelop's `/MonoDevelop/ProjectModel/Gui/ItemOptionPanels`. The [CBinding manifest](https://github.com/mhutch/cbinding/blob/master/CBinding/Properties/Manifest.addin.xml) registers classes beneath a Build section. Zero uses one path and lets the provider choose its category and visibility.

## Try a named build

1. Open **Build > Configurations**, enter `Profile`, then choose **Add configuration**. New configurations start with defaults. Names are unique ignoring case. Use 1–64 ASCII letters, digits, hyphens or underscores, starting with a letter or digit. Device names such as `CON` are reserved.
2. With Profile selected in the tab, set **Build > Output** and **Debug > Symbols** for Zero, or **Build > Compiler** for NSIS.
3. Press **Ctrl+S** or choose **File > Save**. Save All includes changed property tabs. If validation fails, correct the highlighted page and save again.
4. Select Profile on the startup project's toolbar and build. Build, Rebuild, Clean and Run use that selection. Pending startup properties are saved first. Removing the selected configuration returns the toolbar to Debug.

Project debugging keeps the selected configuration and forces symbols for that invocation. Standalone debugging uses Debug. The Zero debugger supports Windows x86. Launch arguments, directory and environment on Build > General apply to Run Without Debugging.

### Zero Assembly example (.zproj)

```xml
<Project Version="1">
  <Entry Path="main.zasm" Point="begin" />
  <IncludeDirectory Path="include" />
  <Configuration Name="Profile" DebugSymbols="true"
    OutputName="Demo" OutputFolder="bin" Arguments="--trace"
    WorkingDirectory="." Environment="MODE=trace&#xA;LOG=verbose" />
  <Package Title="Demo" Version="1.0" Authors="Example" />
  <Dependencies>ExampleLib 1.0</Dependencies>
  <Formatting ColumnWidth="100" TabWidth="4" IndentWidth="2"
    LineEndings="LF" Spaces="true" Trim="true" />
  <StandardHeader>; {FileName}</StandardHeader>
</Project>
```

For a Windows executable this produces `.zeroide/Profile/main.zasm/bin/Demo.exe` beside the startup source. Output names and subfolders follow configuration naming rules. Clean targets the selected artifact and its associated files. Debug generates symbols by default. Release and new named configurations default to symbols off.

### NSIS example (.nsisproj)

```xml
<Project>
  <Startup>setup.nsi</Startup>
  <Configuration Name="Shipping" Defines="PRODUCT=Demo&#xA;OFFICIAL"
    WarningsAsErrors="true" Arguments="/S" />
</Project>
```

The compiler receives a separate definition for each line (`NAME` or `NAME=value`) and the warnings-as-errors option when enabled. The script can use `OutFile "${PRODUCT}.exe"`. Choose distinct installer names in the script if builds should coexist. Clean leaves script-owned installers intact. Installer launch uses the shell and does not support custom environment variables.

## Register a project page

Reference `Zero.Ide.Extensibility` and Avalonia. In the add-in manifest, give each page a unique ID and the fully qualified name of a public class with a parameterless constructor.

```xml
<Extension path="/Zero/Ide/ProjectProperties">
  <Page id="Example.Listing" class="Example.ListingPage" />
</Extension>
```

`ProjectPropertiesPage` derives from `PropertiesPage` and implements `IProjectPropertiesPageProvider`. Both contracts share `IPropertiesPage`. The optional `ProjectFormPage` subclass supplies text fields, switches and change tracking. For a fully custom layout, return an Avalonia UserControl written in AXAML or C#. This example uses a small observable view model from the SDK.

```csharp
using System;
using Avalonia.Controls;
using Avalonia.Data;
using Zero.Ide.Extensibility.Dialogs;

namespace Example;

public sealed class ListingPage : ProjectPropertiesPage
{
  private PropertyField _model = null!;
  public override string Category => "Build";
  public override string Title => "Listing";
  public override bool IsConfigurationSpecific => true;

  public override bool IsVisibile() =>
    Context.ProjectPath.EndsWith(".zproj", StringComparison.OrdinalIgnoreCase);

  public override void Initialize() =>
    _model = new PropertyField((string?)Context.Settings.Attribute("Listing") ?? "", Context.MarkChanged);

  public override UserControl CreatePage()
  {
    var box = new TextBox { Watermark = "Listing file name" };
    box.Bind(TextBox.TextProperty, new Binding(nameof(PropertyField.Value)) { Mode = BindingMode.TwoWay });
    return new UserControl { DataContext = _model, Content = box };
  }

  public override bool ValidateChanges() =>
    _model.Value.Length <= 100 || Invalid("Use at most 100 characters.");

  public override void ApplyChanges() =>
    Context.Settings.SetAttributeValue("Listing", _model.Value.Length == 0 ? null : _model.Value);
}
```

For AXAML, replace the body of `CreatePage()` with `return new ListingView { DataContext = _model };` and bind a TextBox to `Value` in that UserControl. A custom view model should call `Context.MarkChanged()` on user edits so close prompts, Save All and pre-build saves detect them.

### Page lifetime and saving

1. The host assigns `Context` and checks `bool IsVisibile()` (the API spelling). Use the project path or XML to filter project types.
2. `void Initialize()` loads the model once per visible instance. Shared pages have a null configuration. Configuration-specific pages have separate instances and retain unsaved values across selector changes.
3. `UserControl CreatePage()` runs on first display. Initialize all data needed for validation even if the page is never displayed.
4. Save supplies a fresh XML draft. Every visible instance across configurations must pass `bool ValidateChanges()` before any `void ApplyChanges()` runs. Return `Invalid(message)` to focus the failing page. Read `Context.Project` or `Context.Settings` again during Apply. Avoid caching XML nodes or writing files from page methods.
5. The host checks the resulting project and replaces the manifest through a temporary file. Changes to file membership are retained. Conflicting project settings on disk require reopening the tab.

`Context.Settings` returns the project root for shared pages or the named Configuration element for scoped pages. Only edit XML your page owns. Configuration attributes other than Name reach compiler providers through `ProjectBuildOptions.Properties`. A new attribute such as Listing requires explicit handling by the compiler provider to affect output. Implement the options-aware Clean overload for custom output locations.

## Code formatters

Register a public `ICodeFormatter` class independently of the properties page. See the [code formatter guide](ide-addins--code-formatters.md) for the SDK reference, defaults, and Zero Assembly and NSIS examples.

```xml
<Extension path="/Zero/Ide/CodeFormatters">
  <CodeFormatter id="Example.Whitespace" class="Example.ExampleFormatter" />
</Extension>
```

```csharp
using System;
using Zero.Ide.Extensibility.Formatting;

namespace Example;

public sealed class ExampleFormatter : WhitespaceFormatter
{
  public override bool Supports(string extension) =>
    extension.Equals(".example", StringComparison.OrdinalIgnoreCase);
}
```

**Edit > Format Document** uses the first matching provider. The supplied whitespace formatter normalizes leading indentation, optionally trims trailing spaces and tabs, and supports Preserve, LF, CRLF, and CR. Save the edited source separately.
