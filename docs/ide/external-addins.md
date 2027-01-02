# Creating Zero IDE add-ins

You can build a C# add-in on a machine with the .NET 10 SDK. You only need Zero IDE to install and run the result.

## Create your first command

Download the three matching NuGet packages from a [Zero IDE release](https://github.com/SuessLabs/Zero.Ide/releases) that includes the SDK. Save `Zero.Ide.Extensibility`, `Zero.Ide.Addin.Sdk`, and `Zero.Ide.Addin.Templates` in a directory called `feed`. Keep NuGet.org enabled for Avalonia and its dependencies.

From the parent directory, run these PowerShell commands. The local source registration is a one-time step. Keep that directory in place for future restores.

```powershell
dotnet nuget add source (Resolve-Path ./feed).Path --name ZeroIDE
dotnet new install (Get-Item ./feed/Zero.Ide.Addin.Templates.*.nupkg).FullName
dotnet new zero-addin -n MyCompany.Hello
Set-Location MyCompany.Hello
dotnet pack -c Release
```

Open the Add-in Manager in Zero IDE, install `bin/Release/MyCompany.Hello.1.0.0.mpack` from disk, and restart the IDE if prompted. Choose **Tools > Hello from MyCompany.Hello** to open a docked text panel.

## Choose a template

Use a unique dotted C# name with `-n`. The name becomes the project, assembly, namespace, and add-in ID.

| Template | Starting point |
| --- | --- |
| `zero-addin` or `zero-command` | Tools command and docked text panel |
| `zero-formatter` | Whitespace formatter for `.example` |
| `zero-language` | MIME type and editor completion for `.example` |
| `zero-options` | Options page with a greeting field |
| `zero-statusbar` | Right-aligned Avalonia status item |
| `zero-project` | Project binding for `.exampleproj` |
| `zero-toolchain` | Compiler provider for the example binding |

The project and toolchain examples share the ID `Example.Compiler`. Replace that ID in both projects and implement your compiler invocation before building real projects. The starter provider returns a diagnostic until you do.

## Package an existing project

Use a single-target `net10.0` class library. Reference `Zero.Ide.Addin.Sdk` with `PrivateAssets="all"` at the version matching the IDE release. It brings in `Zero.Ide.Extensibility` and Avalonia. The packaging tool runs at build time and needs no separate installation.

* Put one `*.addin.xml` at the project root. Use a fully qualified `id`, import the project DLL under `Runtime`, and declare the `Zero.Ide` API dependency at version `1.0`. See the [extension point reference](https://github.com/SuessLabs/Zero.Ide/blob/master/docs/ide/ide-addins.md).
* Set a numeric project `Version`, such as `1.2.0`. Packing writes this into the packaged manifest and leaves your source file unchanged. The host API version is independent of this version.
* Implement public concrete classes in the main assembly. Packing checks the extension paths, node names, and declared class names against the IDE manifest and compiled metadata. Test interface compatibility and behavior in the IDE.
* Private managed references copied to the output root are included automatically. To ship a resource, set `CopyToOutputDirectory="PreserveNewest"` on its project item. Only mark files you intend to distribute. The SDK adds runtime imports for these files.
* The SDK excludes its shared contracts, Avalonia, MicroCom.Runtime and Lite.Addins from automatic reference packaging. Native libraries and runtime-specific dependency selection require manual handling.
* Run `dotnet pack -c Release` for an installable `.mpack`. Use `-o` to direct the package to a CI artifact directory.
