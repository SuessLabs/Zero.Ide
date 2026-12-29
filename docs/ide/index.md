---
title: Zero IDE User Guide
---

# Zero IDE User Guide

## Install on Windows

Use a Windows x64 computer for this walkthrough and source debugging.

1. Open the [latest Zero IDE release](https://github.com/SuessLabs/Zero.Ide/releases/latest).
2. Run the Windows x64 Zero IDE setup, which installs the IDE and the bundled
   compiler under a shared root. For a portable installation, extract the full
   archive and keep the `ide` and `bin` directories beside each other.
3. Launch `ide/Zero.Ide.exe`. If needed, open **Tools > Options > Languages > Zero Compiler**
   to select `bin/zero.exe`. The IDE discovers the sibling compiler when the
   compiler setting is blank.

The IDE and compiler have independent versions. The setup and portable archive
bundle a compatible pair. See [Build from source](building.md) for development
and packaging instructions.

## Create your first project

1. Select **New Project...** on the Welcome Page or **File > New Project...**.
2. Choose **Zero Assembly > Console Project** and click **Next**.
3. Name the project `HelloZero`. Choose a parent folder and check the preview.
4. Click **Next** to create and open `HelloZero.zero`. Expand the project in Solution Explorer and double-click `HelloZero.zasm`.
5. Choose **Build > Build** (`Ctrl+B`) to compile or press **F5** to debug the startup project.

To add a file, right-click the project in Solution Explorer and choose **Add New File...**. Pick a template, enter a filename and click **Create**. The project keeps its current startup entry.

See [Custom projects, templates, and language add-ins](ide-addins--custom-project-and-templates.md) to contribute a template.

## Start with a single assembly file

1. Create a writable folder named `HelloZero`, then select it with **File > Open Folder...**.
2. Choose **File > New...** (`Ctrl+N`), select **ZASM > Console source**, enter `hello` and click **Create**.
3. Choose **File > Save As...** and save `hello.zasm` in the folder. See [Hello, Zero Assembly](https://suesslabs.github.io/ZeroCompiler/zasm/zasm-01-05-hello-zero-assembly.html) for the language walkthrough.
4. Choose **Build > Build** (`Ctrl+B`). Open **Build > Build Output...** to see the compiler's output and diagnostics.
5. Choose **Build > Run Without Debugging** to launch the program. To keep
   console output visible after it exits, run the generated executable from
   an open terminal.

Use [Project Properties](ide-addins--project-config.md) to define named builds.
Zero Assembly writes artifacts under `.zeroide/<configuration>/<source-file>/`
beside the source file. For a Debug build of this example, open
`.zeroide/Debug/hello.zasm/hello.exe` from the terminal.
If the compiler reports a missing header, check the selected compiler path and
keep the installed `include` directory with the compiler distribution.

## Debug a program

Set a breakpoint on an instruction with `F9`, then press `F5` to start
debugging. The debugger starts paused at entry. Press `F5` again to continue
to the breakpoint. Use the docked debugger panel to inspect registers while
execution is paused. Press `F10` to step over the current instruction or call,
and `Shift+F5` to stop the session.

Standalone debugging uses Debug. Projects keep the selected configuration and generate a debug map. Save changes to included headers
before starting. Source editors are read-only during the session. See the
[debugger guide](https://suesslabs.github.io/ZeroCompiler/debugger/) for
source maps and current debugger capabilities.
