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
another compiler checkout, set the MSBuild `ZeroCompilerSourceRoot` property
to that checkout's `source` directory.

When running the IDE during development, select your Zero CLI executable in
**Tools > Options > Compilers > Zero Compiler**.

## Package the IDE

From the repository root, run `./publish.ps1 -Runtime win-x64` to build the
self-contained IDE and native compiler payloads and create Windows installers.
Use `-StageOnly` to stop after creating the payloads. The
[installer guide](https://github.com/SuessLabs/Zero.Ide/blob/master/installer/README.md)
covers native build prerequisites, packaging for other platforms, and the shared
install layout.
