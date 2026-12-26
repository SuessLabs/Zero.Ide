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

Multi-Project Solution and Folders:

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

Solution with specified Startup Project:

```xml
<Solution StartupProject="test/MyProj.Tests/MyProj.Tests.zproj">
  <Project Path="src/MyProj/MyProj.zproj" />
  <Project Path="test/MyProj.Tests/MyProj.Tests.zproj" />
</Solution>
```

### Project folders

Right-click a project or a local folder and choose **New Folder**. The name is selected in the tree. Type a name and press **Enter** or click away to create the directory. Press **Escape** to cancel. The project records relative paths such as `<Folder Path="src/shared" />` so empty folders stay visible when you reopen the project. A standalone folder workspace creates the directory directly. Virtual solution groups do not represent directories.

Right-click an existing local folder and choose **Rename**, or click its selected name again after the double-click interval. The editor selects the entire folder name. Press **Enter** to rename it or **Escape** to cancel. Renaming updates the owning project's folder, file, startup and include paths, including references in collapsed subfolders. Open tabs retain their unsaved changes. References in source code and other projects are unchanged.

**Delete** asks for confirmation before permanently removing the folder and **all** its contents, including files hidden from Solution Explorer. Confirming closes affected tabs, discards their unsaved changes and removes the corresponding project references. A folder containing the project's required startup file cannot be deleted. Workspace roots and virtual solution groups do not offer these folder actions.

### Drag and drop

Drag a physical folder onto another folder in the same project, or onto the project root. The entire directory moves on disk, including unlisted files and empty subfolders. Solution Explorer expands the destination and selects the moved folder. The IDE updates nested file, folder, include and startup paths in the owning project and keeps unsaved tabs open. It won't merge folders, overwrite an existing destination or move a folder into itself or a descendant.

Drag a declared project file onto another folder within the same project, or onto the project itself to move it back to the root. The IDE moves the file on disk, updates matching file and startup references, and keeps unsaved edits in its open tab. Existing destinations are never overwritten. Linked files outside the project directory cannot be moved this way. References in source code and other projects are unchanged.

Drag one or more local files from your file manager onto a project in Solution Explorer to copy them beside its project file. Drop them onto a physical folder under that project to copy them into that folder instead. The highlighted row determines the destination. Standalone folder workspaces, solution folders and individual file rows do not accept drops.

The IDE checks the project's registered file types and saves the new references together. Files already in the destination can be added in place. A conflicting filename or unsupported file stops the batch without overwriting existing files. Use **Add Existing File...** to reference files in another directory without copying them.

### Context Menu

* Open a `.zero`, `.zproj`, or `.nsisproj` file with **File > Open** or **Open Solution or Project** in Solution Explorer. Solution paths are relative to the `.zero` file. Other project types can appear in the tree.
* Right-click a project in Solution Explorer and choose **Add Existing File...** to select one or more files. The picker uses the file extensions registered by the project add-in. For NSIS, you can select `.nsi`, `.nsh`, and `.nsl` together. The IDE leaves the files in place and records each new reference as a project-relative `<File Path="..." />` element. Existing references are skipped and the startup file stays selected.
* Right-click a file under a project and choose **Remove from Project** to remove its reference from that project. The file stays on disk, open editor tabs stay open, and other projects keep their references. The command is disabled for the required startup file. In an NSIS project, choose **Set as Startup File** on another script first.
* Choose **Delete** to remove the reference and permanently delete the file from disk. Check the full path in the confirmation dialog before choosing **Delete**. This closes the file's editor tab and discards any unsaved edits. Other projects keep their references to the deleted file. **Cancel** leaves the file, editor, and project unchanged. The required startup file is protected from deletion.
* Right-click a `.zproj` or `.nsisproj` in an open solution and choose **Set as Startup Project**. The project appears in bold and the IDE saves its relative path in the solution's `StartupProject` attribute. Without that attribute, the first supported project in declaration order is the startup project, including projects inside solution folders.



Open a folder and choose **File > Save as Solution...** to collect its Zero projects and loose Zero source and header files into a new solution. Select the solution in Solution Explorer to save it, save a copy, or close it from the File menu. Saving a copy to another directory keeps its references pointed at the same files. Selecting a Zero project makes its **Save** command available.

## NSIS project (.nsisproj)

### Configuring

Under **Tools > Options > Languages > NSIS**, use **...** to select the folder containing `makensis.exe`. **Download** opens the [NSIS download page](https://nsis.sourceforge.io/Download).

```xml
<Project>
  <Startup>setup.nsi</Startup>
  <File Path="tools.nsi" />
  <File Path="common.nsh" />
</Project>
```

### Building Projects

On Windows, **F5** compiles the startup script and launches the installer specified by its `OutFile` directive after a successful build. With no project open, **F5** uses the active saved `.nsi` file. Use **Build** to compile without launching.


### Setting Startup File

Right-click an `.nsi` file in Solution Explorer and choose **Set as Startup File**. The script appears in bold and the IDE saves the change in the `.nsisproj` file. **F5** uses the new script immediately if its project is the startup project.

Use exactly one `Startup` element with a project-relative script path. The equivalent attribute form is `<Startup Path="setup.nsi" />`. Additional `File` elements list files in Solution Explorer. The NSIS Language add-in provides highlighting and IntelliSense for `.nsi`, `.nsh`, and `.nsl` files.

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

`Entry` and `IncludeDirectory` paths are relative to the `.zproj` file. Repeat `IncludeDirectory` to add more search paths. If `Point` is omitted, the compiler uses its default entry point.

Press **F5** to build and run the startup project, regardless of which editor tab is active. Opening a standalone `.zproj` makes it the startup project. The bundled compiler currently builds `.zasm` entries.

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
