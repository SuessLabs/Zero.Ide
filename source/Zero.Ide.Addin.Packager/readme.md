# Zero.Ide.Addin.Sdk

`Zero.Ide.Addin.Sdk` adds Zero IDE packaging to a C# class library. Run
`dotnet pack` to turn your compiled DLL, `.addin.xml` manifest, private
dependencies and resources into a single `.mpack` file. Users install that
file through Zero IDE's Add-in Manager.

You need the .NET 10 SDK and one Zero IDE package, `Zero.Ide.Addin.Sdk`.
It includes the public C# contracts, XML documentation, packaging tool,
Lite.Addins and a copy of the IDE's extension definitions.
You can build on a CI machine without installing Zero IDE or cloning its repository.

The source project and executable are named `Zero.Ide.Addin.Packager`.
Use `Zero.Ide.Addin.Sdk` in your project's `PackageReference`. NuGet imports
`Zero.Ide.Addin.Sdk.targets` automatically to run the bundled packager.

## Which package do I need?

| Package | Purpose |
| --- | --- |
| `Zero.Ide.Addin.Sdk` | Reference this in your project to implement contracts such as `IIdeCommand` and build an installable package. |
| `Zero.Ide.Addin.Templates` | Optional. Install with `dotnet new install` to create starter projects. |

If you previously referenced `Zero.Ide.Extensibility` separately, remove that
package reference when upgrading. Keep your existing `Zero.Ide.Extensibility`
namespaces. NuGet restores Avalonia automatically.

## Build a working command

To start with a template, make both packages available from your configured NuGet sources and run

```powershell
dotnet new install Zero.Ide.Addin.Templates
dotnet new zero-addin -n MyCompany.Hello
cd MyCompany.Hello
dotnet pack -c Release
```

Install `bin/Release/MyCompany.Hello.1.0.0.mpack` from disk in the Add-in Manager.
Choose **Tools > Hello from MyCompany.Hello** to open the example text panel.
Use `dotnet pack -c Release -o artifacts` to choose a different output directory.

## Add packaging to an existing project

Use a single-target `net10.0` class library. Choose the SDK version that matches
your IDE release. In this example, `0.6.0.61` selects the SDK and `1.0.0` is
the version of your own add-in.

```xml
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <TargetFramework>net10.0</TargetFramework>
    <Version>1.0.0</Version>
  </PropertyGroup>
  <ItemGroup>
    <PackageReference Include="Zero.Ide.Addin.Sdk" Version="0.6.0.61" PrivateAssets="all" />
  </ItemGroup>
</Project>
```

For a project named `MyCompany.Hello`, implement `IIdeCommand` in a public
`MyCompany.Hello.HelloCommand` class. Place exactly one manifest next to the
project file, for example `Hello.addin.xml`.

```xml
<Addin id="MyCompany.Hello" name="Hello">
  <Runtime>
    <Import assembly="MyCompany.Hello.dll" />
  </Runtime>
  <Dependencies>
    <Addin id="Zero.Ide" version="1.0" />
  </Dependencies>
  <Extension path="/Zero/Ide/Commands">
    <Command id="MyCompany.Hello.Show" label="Hello" class="MyCompany.Hello.HelloCommand" />
  </Extension>
</Addin>
```

The dependency version `1.0` identifies the host API. When you release a new
version of your add-in, change the project's numeric `Version`. The packager
writes it into a temporary copy of the manifest and leaves the source unchanged.

## What happens during packing?

1. The `PackZeroAddin` target in `Zero.Ide.Addin.Sdk.targets` builds the project
   unless you specify `--no-build`. It replaces the usual NuGet package output
   with an installable `.mpack`.
2. MSBuild writes the list of additional files to `ZeroAddin.files` in the
   intermediate output directory. It includes private DLLs copied to the
   output root and files marked for copying to the output directory.
3. The bundled `Zero.Ide.Addin.Packager` tool checks the manifest against `Zero.Ide.addin.xml`
   and reads type names from the compiled assembly without executing it.
4. The tool stages the imports, asks Lite.Addins to create the archive, restores
   the manifest dependencies in the `addin.info` header and checks the package
   identity and dependencies before writing the result.

Automatic reference collection excludes the host's `Zero.Ide.Extensibility`,
Avalonia, Lite.Addins and `MicroCom.Runtime` assemblies. To include a resource,
add an item such as `<None Update="Data/example.txt" CopyToOutputDirectory="PreserveNewest" />`
inside an `ItemGroup`. Review copied files before distributing the package.

## Troubleshooting

If packing reports `ZERO001`, read the message that follows the error code.
Check that the assembly import matches the DLL name exactly, the host API
version matches the bundled manifest, and the extension path accepts the
specified node. A registered class must be a public, non-abstract top-level
type in the main assembly. Test the add-in in Zero IDE to verify its interface
implementation and runtime behavior.

See the [external add-in guide](https://github.com/SuessLabs/Zero.Ide/blob/master/docs/ide/external-addins.md)
for local NuGet source setup and the [extension point reference](https://github.com/SuessLabs/Zero.Ide/blob/master/docs/ide/ide-addins.md)
for other contributions.
