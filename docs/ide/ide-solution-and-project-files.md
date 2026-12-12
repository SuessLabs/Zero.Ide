---
title: Solution and Project Files
---

# Solution and Project Files

Zero IDE supports both Solution and Project files. Where solutions (_similar to workspaces_) can contain multiple projects.

## Zero Solutions (.ZERO)

The solution files are for collections of projects and files, similar to the [Microsoft Solution (.slnx) file](https://learn.microsoft.com/en-us/visualstudio/extensibility/internals/solution-dot-slnx-file?view=visualstudio)

### Basic solution file

```xml
<Solution>
  <Project Path="src/MyProj/MyProj.zproj" />
  <Project Path="test/MyProj.Tests/MyProj.Tests.zproj" />
</Solution>
```

### Solution with folders and file

```xml
<Solution>
  <Project Path="src/MyProj/MyProj.zproj" />
  <Project Path="test/MyProj.Tests/MyProj.Tests.zproj" />

  <Folder Name="/Source/">
    <File Path="README.md" />
    <Project Path="src/App/App.csproj" />
  </Folder>
</Solution>
```

## Zero Project (.ZPROJ)

The Zero Project files (`.zproj`) are for `.zasm` and `.zsrc` language files.

```xml
<Project Version="1">
  <Entry Path="main.zasm" Point="start" />
  <IncludeDirectory Path="include" />
</Project>
```

* `Entry` - Sets the initial entrypoint file and label/function of the application.
  * `Path="main.zasm"` - Tells the compiler which file is the main application.
  * `Point="start"` - Tells the compiler which label/function to execute on start.

### Future Features

#### Defining project type

The `<Architecture />` element will provide various project configurations, so that you don't have to define them in your source files.

If/when there is a conflict between the two, the source file will have priority. A warning will be provided.

The following attributes provide customizations:

* Formats: Defines the output container type.
  * Example: `Target="PE"`
  * `MZ`  - _DOS 16-bit executable_
  * `PE`  - _Protable Executable_
    * _Supports: GUI, Console, Native, DLL, WDM, EFI, EFIboot, EFIruntime, NX_
  * `ELF` - _Unix/Linux relocatable object files_
  * `ARM` - _TBD_
* Targets:
  * Example: `Target="x86-64"`
  * `x86`     - _32 bit. Overrides `Processor` with warning._
  * `x86-64`  - _64 bit. Overrides `Processor` with warning._
* Processor (_optional_): Defines the processor architecture. (`Processor="64"`)
  * `16`
  * `32`
  * `64`
* Linkable Object (_optional; default blank/null_): `Linkable="COFF"` (_`COFF`_)
* Stack:
  * Example-1: `Stack="[Reserve],[Commit]"`
  * Example-2: `Stack="1048576,4096"` (_Reserve 1 MB virtual stack, comit 4 KB initially_)
  * Exapmle-3: `Stack="0x100000,0x1000"`.
  * Default 4096 bytes reserved (`0x1000`), 4696 bytes committed (`0x1000`).
  * Standard C/C++ linkers typically default to 1MB reserve.
* Heap:
  * Example-1: `Heap="[Default],[Commit]"`
  * Example-2: `Heap="1048576,65536"` (_Reserve 1MB default heap, commit 64 KB initially_)
  * Exapmle-3: `Heap="0x100000,0x10000"`.
  * Default 65536 bytes reserved (_0x10000 / 64 KB_), 0 bytes comitted (_0x00_).
