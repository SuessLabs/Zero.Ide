# Compiler providers

Register a compiler under `/Zero/Ide/CompilerProviders` to handle Build, Rebuild, and Clean for a language. Implement [ICompilerProvider](../../source/Zero.Ide.Extensibility/Build/ICompilerProvider.cs) in the add-in assembly. The IDE handles saving files, reporting build progress, and launching the result for Run or Debug.

## How the IDE selects a provider

1. A [project binding](ide-addins--project-bindings.md) declares a buildable source suffix in `FileTypes` and exposes a `CompilerId`. For a project, the startup source supplies the suffix. For a standalone file, the saved file supplies it.
2. [CompilerService](../../source/Zero.Ide/Services/Build/CompilerService.cs) looks up that suffix and passes the binding's `CompilerId` to [AddinHost.GetCompiler](../../source/Zero.Ide/Addins/AddinHost.cs).
3. The host finds the matching `CompilerProvider` node, creates the class, and caches the instance by ID. Keep each build's paths, options, process, and diagnostics local to that call.

The `id` must match `CompilerId` exactly, including case. The `class` attribute gives the fully qualified name of a public implementation with a parameterless constructor in an assembly imported by the add-in. A binding's own registration ID identifies the project type separately.

## ICompilerProvider contract

```csharp
Task<CompilerProviderResult> BuildAsync(
  string compilerPath, string sourcePath, string configuration, bool cleanFirst);

Task<CompilerProviderResult> BuildAsync(
  string compilerPath, string sourcePath, string configuration, bool cleanFirst,
  ProjectBuildOptions options);

void Clean(string sourcePath, string configuration);

void Clean(string sourcePath, string configuration, ProjectBuildOptions options);
```

| Parameter | Meaning |
| --- | --- |
| `compilerPath` | The binding's configured tool location. Zero expects the CLI executable. NSIS expects its containing directory. |
| `sourcePath` | Absolute path to the saved source or project's startup file. |
| `configuration` | The effective configuration name, including custom names such as Profile. |
| `cleanFirst` | True for Rebuild. Remove the selected build's previous artifacts before compiling when the toolchain requires it. |
| `options` | Resolved project inputs and the selected configuration's settings. |

Implement the four-argument build and two-argument clean methods. For project builds, implement the five-argument build method too. Its default implementation throws `NotSupportedException`. The three-argument clean method delegates to the two-argument version by default. Override it when project settings affect output locations.

### ProjectBuildOptions

* `IncludeDirectories` contains absolute search directories in project order. `EntryPoint` is an optional entry label.
* `Properties` contains configuration attributes other than `Name` as strings. Providers read their own keys and tolerate missing optional attributes.
* `DebugSymbols` can be true, false, or null for the provider's default. Project debugging requests symbols for that invocation and retains the selected configuration.
* `Arguments`, `WorkingDirectory`, and `EnvironmentVariables` describe Run Without Debugging. Keep launch arguments separate from compiler switches.

See [Project Properties](ide-addins--project-config.md) for the XML layout and how add-in pages edit these settings.

### CompilerProviderResult

Return a task that completes after the compiler exits and its output is ready. Keep the complete transcript even when the compiler reports structured diagnostics.

| Member | Meaning |
| --- | --- |
| `ExitCode` | Zero indicates success. Use a nonzero value for a failed build, including a missing expected output. |
| `Output` | Diagnostics to display in Build Output, including compiler errors and warnings. |
| `OutputPath` | The actual executable or installer path to launch after success. On failure the IDE ignores this field. |
| `Diagnostics` | Optional structured errors, warnings and informational messages for the Error List. |

Use a descriptive exception for an invalid tool location or a failure to start the compiler. For a normal compilation failure, return the compiler's exit code and diagnostics. Pass individual arguments through `ProcessStartInfo.ArgumentList` and drain both redirected output streams while the compiler runs.

### Reporting diagnostics

Parse the compiler's messages inside the add-in. Use the original source path for included files and resolve relative paths against the compiler working directory. Lines and columns start at one. Use zero for unknown positions and omit the code when the compiler supplies none.

```csharp
return new CompilerProviderResult(1, transcript, string.Empty)
{
  Diagnostics =
  [
    new CompilerDiagnostic(DiagnosticSeverity.Error, "Unknown instruction",
      sourcePath, Line: 12, Column: 3, Code: "EX001"),
  ],
};
```

The IDE publishes the result through Lite.EventIPC. Add-ins subscribed through `SubscribeToBuilds` receive the same diagnostics on `IdeBuildCompletedEvent.Diagnostics`. A failed build from an older provider that returns only text still produces an Error List entry.

Override `BuildWithProgressAsync` for live output and cancellation. For command-line compilers, redirect both output streams and call `await context.CaptureAsync(process)`. It forwards lines to Output and stops the process tree on cancellation. Providers with their own runner can use `context.WriteLine` and `context.CancellationToken` directly.

## Zero Assembly example

The [Zero Language manifest](../../source/Addins/Zero.Ide.Addins.ZeroLanguage/ZeroLanguage.addin.xml) registers the provider selected by [ZeroProjectBinding](../../source/Addins/Zero.Ide.Addins.ZeroLanguage/ZeroProjectBinding.cs).

```xml
<Extension path="/Zero/Ide/CompilerProviders">
  <CompilerProvider id="Zero.Ide.Compiler.Zero"
                    class="Zero.Ide.Addins.ZeroLanguage.ZeroCompilerProvider" />
</Extension>
```

With the Zero CLI executable selected in **Tools > Options > Languages > Zero Compiler**, build this `.zproj` using Profile.

```xml
<Project>
  <Entry Path="main.zasm" Point="begin" />
  <IncludeDirectory Path="include" />
  <Configuration Name="Profile" OutputName="Demo" OutputFolder="bin"
                 DebugSymbols="true" />
</Project>
```

[ZeroCompilerProvider](../../source/Addins/Zero.Ide.Addins.ZeroLanguage/ZeroCompilerProvider.cs) uses a temporary source for the entry label, passes each include directory with `-I`, and requests symbols with `--debug`. It compiles to a staging file and inspects the generated format before publishing. A Windows PE build produces `.zeroide/Profile/main.zasm/bin/Demo.exe` relative to the startup source directory. Clean uses the same configuration and output settings to remove the generated files and associated debug maps.

## NSIS example

The [NSIS manifest](../../source/Addins/Zero.Ide.Addins.NsisLanguage/NsisLanguage.addin.xml) registers the provider selected by [NsisProjectBinding](../../source/Addins/Zero.Ide.Addins.NsisLanguage/NsisProjectBinding.cs).

```xml
<Extension path="/Zero/Ide/CompilerProviders">
  <CompilerProvider id="Zero.Ide.Compiler.Nsis"
                    class="Zero.Ide.Addins.NsisLanguage.NsisCompiler" />
</Extension>
```

Set **Tools > Options > Languages > NSIS > NSIS Path** to the directory containing `makensis.exe` on Windows or `makensis` on other platforms. Select Shipping for this `.nsisproj`.

```xml
<Project>
  <Startup>setup.nsi</Startup>
  <Configuration Name="Shipping" Defines="PRODUCT=Demo&#xA;OFFICIAL"
                 WarningsAsErrors="true" />
</Project>
```

A corresponding `setup.nsi` can use the supplied definition in its output filename.

```nsis
OutFile "${PRODUCT} Setup.exe"
RequestExecutionLevel user
Section
SectionEnd
```

[NsisCompiler](../../source/Addins/Zero.Ide.Addins.NsisLanguage/NsisCompiler.cs) runs MakeNSIS in the script directory. On Windows the configuration adds `/DPRODUCT=Demo`, `/DOFFICIAL`, and `/WX`. Other platforms use a hyphen prefix. The provider reads the expanded output path from the compiler log and verifies that the reported installer exists. Here the result is `Demo Setup.exe`. MakeNSIS rebuilds the entire installer each time. Clean leaves the script's installer in place.

## Troubleshooting

* **No compiler registered for a suffix** — check the saved startup file extension and the binding's `Buildable` flag.
* **Compiler add-in unavailable** — compare the binding's `CompilerId` with the registered provider ID and verify the class namespace after moving files. Restart the IDE after updating registrations.
* **Wrong output cleaned** — use the same output path calculation in Build and Clean, including configuration-specific overrides. Limit deletion to files the provider owns.
