---
title: Build Zero IDE from Source
---

# Build Zero IDE from Source

Install the .NET 10 SDK and PowerShell 7.2 or later. Clone with submodules to
get the pinned compiler, debugger, and Lite.Addins dependencies.

```powershell
git clone --recurse-submodules https://github.com/SuessLabs/Zero.Ide.git
cd Zero.Ide
./build.ps1
dotnet test source/Zero.Ide.Tests/Zero.Ide.Tests.csproj -c Release --no-build
dotnet run --project source/Zero.Ide/Zero.Ide.csproj
```

Open `source/Zero.Ide.slnx` to work on the IDE in Visual Studio. After pulling
a submodule update, run `git submodule update --init --recursive`. To use
another compiler checkout, set the MSBuild `ZeroLangSourceRoot` property
to that checkout's `source` directory.

The pinned compiler and debugger sources live in `libs/Zero.Language`. Reload
an open solution after dependency-path changes so Visual Studio refreshes its
project references and restore caches.

When running the IDE during development, select your Zero CLI executable in
**Tools > Options > Languages > Zero Compiler**.

## Build for Publishing

`./publish.ps1 -Runtime win-x64` builds self-contained IDE and native CLI payloads
and their Windows installers. `-StageOnly` creates payloads without installer tools.
The portable release places `ide` and `bin` beside one another for automatic compiler discovery.

Full publishing builds two packages in `publish/nuget`. Use
`./publish.ps1 -NuGetOnly` to skip the installers and native tools. Upload
`Zero.Ide.Addin.Sdk` first, followed by the matching optional
`Zero.Ide.Addin.Templates` package. The scripts never push packages to NuGet.org.

The [Packager project](../../source/Zero.Ide.Addin.Packager/Zero.Ide.Addin.Packager.csproj)
builds the `Zero.Ide.Addin.Packager` executable. Its explicit `PackageId` keeps
the public NuGet name `Zero.Ide.Addin.Sdk`. NuGet imports
`build/Zero.Ide.Addin.Sdk.targets` by that name. The target invokes
`tools/net10.0/Zero.Ide.Addin.Packager.dll` when a developer packs an add-in.

The IDE and bundled add-ins reference the `Zero.Ide.Extensibility` project.
The SDK ships its DLL and XML documentation under `lib/net10.0`.

To build only the SDK package without clearing existing artifacts, run

```powershell
dotnet pack source/Zero.Ide.Addin.Packager/Zero.Ide.Addin.Packager.csproj -c Release -o publish/nuget
```

**Keep only disposable files in `output` and `publish`.** Scripts empty their
destination folders before starting, including hidden files and subdirectories.
Previous artifacts are removed even if the new build fails. Cleanup stops if
a destination or any of its contents is a symbolic link or junction.

| Command | Folders emptied |
| --- | --- |
| `./build.ps1` | `output` |
| `./publish.ps1 -StageOnly` | `output` |
| `./publish.ps1` | `output` and `publish` |
| `./publish.ps1 -NuGetOnly` | `output` and `publish` |

## Choose a build configuration

| Configuration | Lite.Addins dependency | Command |
| --- | --- | --- |
| Debug | NuGet.org packages | `./build.ps1 -Configuration Debug` |
| DebugAddins | Local projects under `libs/Lite.Addins/source` | `./build.ps1 -Configuration DebugAddins` |
| Release | NuGet.org packages | `./build.ps1 -Configuration Release` |

Debug and Release use Lite.Addins packages from NuGet.org. To step through the
local Lite.Addins projects, install the .NET 11 SDK alongside .NET 10 and select
**DebugAddins** in Visual Studio or run `./build.ps1 -Configuration DebugAddins`.

`DebugAddins` uses debug symbols and Avalonia diagnostics, just like `Debug`.
Install the .NET 11 SDK alongside .NET 10 for this configuration because the
local `Lite.Addins` projects also target .NET 11. Zero IDE still targets .NET 10.
The solution maps the dependency projects to their Debug configurations.

When switching configurations, allow NuGet to restore the matching dependency
graph. Package versions are managed in `source/Directory.Packages.props`.
To run the locally built IDE after building DebugAddins, use
`dotnet run --project source/Zero.Ide/Zero.Ide.csproj -c DebugAddins --no-build`.

## Package the IDE

From the repository root, run `./publish.ps1 -Runtime win-x64` to build the
self-contained IDE and native compiler payloads and create Windows installers.
Use `-StageOnly` to stop after creating the payloads. The
[installer guide](https://github.com/SuessLabs/Zero.Ide/blob/master/installer/README.md)
covers native build prerequisites, packaging for other platforms, and the shared
install layout.
