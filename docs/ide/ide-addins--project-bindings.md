# Project bindings

A project binding tells Zero IDE how to read a project file and which source files a compiler accepts. Implement [IProjectBinding](../../source/Zero.Ide.Extensibility/Projects/IProjectBinding.cs) when adding a project format. To add settings to an existing format, register a [Project Properties page](ide-addins--project-config.md) instead.

## Registration

The [IDE manifest](../../source/Zero.Ide/Addins/Zero.Ide.addin.xml) declares the extension point. A language add-in contributes a `ProjectBinding` node under the same path. The path is a key in the add-in registry. It has no relationship to a folder on disk.

The [Zero Language manifest](../../source/Addins/Zero.Ide.Addins.ZeroLanguage/ZeroLanguage.addin.xml) contains these two registrations.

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

* `ProjectBinding.id` identifies the contribution. Give it a unique, stable value.
* `ProjectBinding.class` names a public implementation of `Zero.Ide.Extensibility.Projects.IProjectBinding` in the add-in's imported assembly. Provide a public parameterless constructor so Lite.Addins can create it.
* The binding's `CompilerId` must match the **compiler provider's** `id`. Here it returns `Zero.Ide.Compiler.Zero`. The binding and compiler are registered separately.

## How the IDE chooses a compiler

1. [AddinHost](../../source/Zero.Ide/Addins/AddinHost.cs) discovers enabled bindings and builds a [suffix index](../../source/Zero.Ide/Services/Projects/ProjectBindings.cs) once per registry.
2. Opening `Demo.zproj` selects the binding for `.zproj`. The [workspace loader](../../source/Zero.Ide/Services/Workspace/ProjectWorkspaceLoader.cs) loads the `Project` root and calls `ReadEntry`. The host resolves relative paths against the manifest directory and reads shared file membership and named configurations.
3. Building or cleaning selects a binding by the **saved startup source suffix**. For `main.zasm`, the compiler service looks up the owner of `.zasm` and resolves its `CompilerId`. This also supports building a standalone source file.
4. The IDE passes the selected configuration and project options to the compiler. Launch behavior depends on the binding's debugging and installer flags.

A project can load successfully yet fail to build if its startup file has no buildable registration. For example, the Zero reader accepts a `.zsrc` entry, but the bundled Zero compiler accepts only `.zasm`.

## IProjectBinding reference

| Member | Default | Purpose |
| --- | --- | --- |
| `string ProjectExtension` | Required | Project suffix including the dot, such as `.zproj`. |
| `string EntryElement` | Required | XML element name used for the startup declaration, such as `Entry` or `Startup`. Use the same name in the reader and generated projects. |
| `string CompilerId` | Required | ID registered under `/Zero/Ide/CompilerProviders`. |
| `IReadOnlyList<ProjectFileType> FileTypes` | Required | Source and auxiliary file types recognized by the binding. |
| `bool IsDefault` | `false` | The first accepted binding marked as default supplies the format for untyped templates. |
| `string? OptionsKey` | `null` | Tools > Options section containing the compiler's `Path`. A null key uses the default binding's compiler settings. |
| `string DefaultCompilerPath` | Empty string | Compiler location to use when the selected settings section has no configured path. |
| `bool SupportsDebugging` | `false` | Indicates that the IDE debugger can launch the compiler's output. |
| `bool RunsInstaller` | `false` | Uses the installer launcher for Run Without Debugging. The installer directory is the default working directory. |

### ReadEntry(XElement project)

The argument is the loaded `Project` root. Validate the startup declaration and return a `ProjectEntry`. Throw `InvalidDataException` with a useful message for missing, duplicate, or unsupported entries. Leave shared XML and path resolution to the host.

| ProjectEntry argument | Meaning |
| --- | --- |
| `Path` | Required startup source path relative to the project file. |
| `Point` | Optional entry label, defaulting to null. |
| `IncludeDirectories` | Optional ordered list of relative include paths, defaulting to null. |

### CanSetStartupFile(string path)

The argument is the candidate source path. Return true to allow **Set as Startup File** in Solution Explorer. The default returns false. This decision is independent of whether the compiler accepts the file. NSIS enables the action for `.nsi` scripts.

### ProjectFileType

Each item takes an `Extension`, an optional `Buildable` flag (default false), and an optional bundled `Icon` resource name (default null). Mark compiler inputs as buildable. Keep headers and supporting files available in the editor without making them build targets.

## Built-in examples

The host handles [automatic file discovery and exclusions](ide-addins--project-config.md#automatic-file-discovery) for all registered project bindings. Bindings specify startup and build behavior. Their file type lists do not limit which local files appear in Solution Explorer.

[ZeroProjectBinding](../../source/Addins/Zero.Ide.Addins.ZeroLanguage/ZeroProjectBinding.cs) reads one `Entry`, an optional entry label, and ordered include directories. It uses the `Compiler` settings section and supports debugging.

```xml
<Project>
  <Entry Path="main.zasm" Point="begin" />
  <IncludeDirectory Path="include" />
</Project>
```

[NsisProjectBinding](../../source/Addins/Zero.Ide.Addins.NsisLanguage/NsisProjectBinding.cs) reads one `Startup` element. It also accepts `<Startup>setup.nsi</Startup>`. It uses the `NSIS` settings section and selects the installer launcher. Only `.nsi` is buildable. The binding also recognizes `.nsh` and `.nsl`.

```xml
<Project>
  <Startup Path="setup.nsi" />
  <ItemGroup>
    <None Remove="output/**" />
  </ItemGroup>
</Project>
```

## Implement a new format

This example adds a hypothetical `.demoproj` format. It expects a single `<Startup Path="main.demo" />` and a separately registered compiler with ID `Example.Compiler.Demo`.

```csharp
using System;
using System.Collections.Generic;
using System.IO;
using System.Xml.Linq;
using Zero.Ide.Extensibility.Projects;

namespace Example;

public sealed class DemoBinding : IProjectBinding
{
  public string ProjectExtension => ".demoproj";
  public string EntryElement => "Startup";
  public string CompilerId => "Example.Compiler.Demo";
  public string OptionsKey => "Demo";
  public IReadOnlyList<ProjectFileType> FileTypes { get; } =
    [new(".demo", Buildable: true), new(".demoh")];

  public bool CanSetStartupFile(string path) =>
    string.Equals(Path.GetExtension(path), ".demo", StringComparison.OrdinalIgnoreCase);

  public ProjectEntry ReadEntry(XElement project)
  {
    var entries = new List<XElement>(project.Elements(EntryElement));
    if (entries.Count != 1)
      throw new InvalidDataException("Expected exactly one Startup element.");

    var path = ((string?)entries[0].Attribute("Path"))?.Trim();
    if (string.IsNullOrEmpty(path) || Path.IsPathRooted(path) || !CanSetStartupFile(path))
      throw new InvalidDataException("Startup requires a relative .demo path.");

    return new ProjectEntry(path);
  }
}
```

```xml
<Extension path="/Zero/Ide/ProjectBindings">
  <ProjectBinding id="Example.Project.Demo" class="Example.DemoBinding" />
</Extension>
```

Register a [compiler provider and options page](ide-addins.md#compiler-providers) for the compiler ID and settings key. Add a [project template](ide-addins--custom-project-and-templates.md) for New Project. To highlight the manifest as XML, register a MIME type ending in `+xml` for `*.demoproj` as shown in the Zero Language manifest.

## Registration checks

* Use a single suffix with a leading dot. Matching ignores case. The registry reserves `.zero` for solutions and rejects extra dots, spaces, path separators, colons, and wildcard characters.
* Keep suffixes distinct within one binding. A project suffix cannot also be a source suffix. Only one binding can own a given buildable suffix. Shared auxiliary suffixes retain the first registered file metadata.
* Restart the IDE after changing a registration. If the project is missing, check trace output for a rejected binding or a class name that no longer matches its namespace.
* Test opening a project, selecting a startup source, building and cleaning it, and rejecting a malformed manifest. See [ProjectBindingTests](../../source/Zero.Ide.Tests/ProjectBindingTests.cs) for existing coverage.
