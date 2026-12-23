# Zero IDE

![Zero IDE logo with Azure and Electric Violet badge](docs/images/zero-logo.png)

[Zero IDE](https://github.com/SuessLabs/Zero.Ide) is an extensable IDE for the [Zero programming language](https://github.com/SuessLabs/ZeroCompiler). Featuring dockable windows, syntax highlighting, build/run/debug commands, and add-ins.

The [Zero programming language and compiler project](https://github.com/SuessLabs/ZeroCompiler) (_AKA: Null Compiler_). **Zero** is a simple, fast, and efficient programming language for the x86-64 architecture.

## Zero Language Suite

* **Zero** - _Zero Assembly and command line compiler tooling (Zero.Cli)_
* **Zero.Ide** - _Integrated Development Environment with debugger support_
* **Zero.Dbg** - _Debugger_

![ZIDE](docs/images/Zero.IDE-Sample-1.png)

## Documentation

Read the [Zero IDE documentation](https://suesslabs.github.io/Zero.Ide/) or browse
its [Markdown source](docs/index.md). The
[Zero Assembly Programmers Guide](https://suesslabs.github.io/ZeroCompiler/zasm/)
covers the assembly language, compiler, and debugger.

To publish the Jekyll site on GitHub Pages, select `master` and `/docs` under
**Settings > Pages > Deploy from a branch**.

## Getting started

Install the .NET 10 SDK and PowerShell 7.2 or later, then run

```powershell
git clone --recurse-submodules https://github.com/SuessLabs/Zero.Ide.git
cd Zero.Ide
./build.ps1
dotnet test source/Zero.Ide.Tests/Zero.Ide.Tests.csproj -c Release --no-build
dotnet run --project source/Zero.Ide/Zero.Ide.csproj
```

Open `source/Zero.Ide.slnx` in Visual Studio. After pulling a dependency update, run `git submodule update --init --recursive`.

The bundled Zero provider references the compiler and debugger through the pinned `libs/ZeroCompiler` submodule. Lite.Addins is pinned independently at `libs/Lite.Addins`. Local overrides can set the MSBuild `ZeroCompilerSourceRoot` property to another compiler checkout's `source` directory.

During development, select the Zero CLI executable in Tools > Options > Languages > Zero Compiler. `./publish.ps1 -Runtime win-x64` builds self-contained IDE and native CLI payloads and their Windows installers. `-StageOnly` creates payloads without installer tools. The portable release places `ide` and `bin` beside one another for automatic compiler discovery.

## Automation

Pull requests and pushes to `develop` and `master` build and run the IDE tests on Windows and Linux. Tests include the rendered headless UI, Git integration, compiler provider, and debugger behavior. PR version automation and installer update checks are also tested.

After the Windows and Linux checks pass for a merged PR, the release workflow commits the new IDE version, creates an annotated `v<version>` tag, and publishes the Windows installers and portable archive. Both branches increment `Build` in `vMajor.Minor.Revision.Build` from the highest known build number. Merges into `develop` publish a GitHub prerelease. Merges into `master` also increment `Revision` and publish a stable release. For example, a `develop` build of `v0.3.4.27` followed by a `master` merge produces `v0.3.5.28`. Repeated runs reuse the PR's version commit and tag. Compiler and debugger versions come from the pinned compiler checkout.

The branch rules require pull requests on `develop` and `master`. Set the Actions secret `VERSION_TOKEN` to a repository-scoped credential with Contents write access whose identity can bypass that rule. GitHub Releases are published with the workflow's repository token. Versioning runs only on verified PR merges.

The updater checks stable releases by default. To receive development builds, enable **Include pre-release updates** under **Tools > Options > Environment > General**.

## Repository extraction

The IDE history was extracted from ZeroCompiler commit `e4699dc0328c2ec4fd9841f19c41d060303be836`. The original Zero.Ide license history was merged into that history. Relevant authors, dates, and commit messages were retained. Filtered commits have new hashes. The compiler repository retains its complete existing history.

See [IDE architecture](docs/ide/ide-architecture.md) for extension points and implementation notes.
