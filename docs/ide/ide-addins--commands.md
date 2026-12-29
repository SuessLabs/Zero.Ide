---
title: Shared IDE commands
---

# Shared IDE commands

The [Zero IDE add-in host](ide-addins.md) exposes commands through `IIdeExtensionContext.Commands`. Each IDE window has its own registry. Use the service on the UI thread to run the same action as a menu, toolbar button, or keyboard shortcut.

| Entry point | Purpose |
| --- | --- |
| `/Zero/Ide/Commands` | Register a Tools menu command in a Lite.Addins manifest. |
| `/Zero/Ide/StatusBar/Left` | Contribute a control alongside status messages. |
| `/Zero/Ide/StatusBar/Right` | Contribute a right-aligned control. |
| `context.Commands.Find(id)` | Get a shared `ICommand` for binding, or `null` for an unknown ID. |
| `context.Commands.CanExecute(id, parameter)` | Check whether the command is available and enabled. |
| `context.Commands.Execute(id, parameter)` | Dispatch an enabled command. Returns `false` for missing or disabled commands. |

The optional parameter defaults to `null`. A successful dispatch can start asynchronous work. Use the corresponding completion event when you need the result.

## Call an existing command

Reference `Zero.Ide.Extensibility` and import `Zero.Ide.Extensibility` for the context and `Zero.Ide.Extensibility.Commands` for command contracts and IDs. Both `IIdeCommand.Execute` and `IIdeContextAware.Initialize` receive the window's context.

```csharp
// Follow the same project and debugger rules as F5.
context.Commands.Execute(IdeCommandId.Start);

// Open Environment > Welcome Page. Omit the page key for the default Options page.
context.Commands.Execute(IdeCommandId.Options, "welcome-page");

// Check for an optional add-in before offering its action.
if (context.Commands.CanExecute("Zero.Ide.Git.ShowStatus"))
  context.Commands.Execute("Zero.Ide.Git.ShowStatus");
```

`Start` chooses between Build and Run and Debug Continue. Use `IdeCommandId.BuildAndRun` to request Build and Run directly. Document-specific actions such as Undo follow the active editor and are outside the window registry.

## Register a Tools command

This example opens a docked panel. Compile the class into `Example.Tools.dll`.

```csharp
using Zero.Ide.Extensibility;
using Zero.Ide.Extensibility.Commands;

namespace Example.Tools;

public sealed class ShowNotes : IIdeCommand
{
  public void Execute(IIdeExtensionContext context)
  {
    var panel = context.ShowTextPanel("Example.Tools.Notes", "Notes");
    panel.Text = context.WorkspacePath ?? "Open a workspace to see its path.";
  }

  public void Dispose()
  {
    // Dispose any subscriptions owned by this command here.
  }
}
```

Place this manifest next to the assembly in `%LOCALAPPDATA%\ZeroIDE\Addins\Packages\Example.Tools` and restart the IDE.

```xml
<Addin id="Example.Tools" version="1.0" name="Example Tools">
  <Runtime>
    <Import assembly="Example.Tools.dll" />
  </Runtime>
  <Dependencies>
    <Addin id="Zero.Ide" version="1.0" />
  </Dependencies>
  <Extension path="/Zero/Ide/Commands">
    <Command id="Example.Tools.ShowNotes"
             label="Notes"
             class="Example.Tools.ShowNotes"
             insertbefore="Zero.Ide.Tools.Options" />
  </Extension>
</Addin>
```

The `id` is a case-sensitive lookup key. Use a unique namespace because the first registration wins. The `label` is the menu text. The optional `insertbefore` places Notes above Options. The host registers the command before initializing status bar items and creates the implementation on first execution.

## Add a status bar button

Add an Avalonia Controls reference to the example project. Put this class in the same assembly and add the extension inside the existing `Addin` element.

```csharp
using Avalonia.Controls;
using Zero.Ide.Extensibility;

namespace Example.Tools;

public sealed class NotesButton : Button, IIdeContextAware
{
  public void Initialize(IIdeExtensionContext context)
  {
    Content = "Notes";
    Command = context.Commands.Find("Example.Tools.ShowNotes");
  }
}
```

```xml
<Extension path="/Zero/Ide/StatusBar/Right">
  <Item id="Example.Tools.NotesButton" class="Example.Tools.NotesButton" />
</Extension>
```

Binding `Command` lets Avalonia follow `CanExecuteChanged`. For a custom click handler, call `context.Commands.Execute("Example.Tools.ShowNotes")` instead of assigning the same action twice. The add-in owns click handling. The IDE positions a status bar control's context menu above it.

## Share a command across Avalonia controls

Inside a view that owns its menu, toolbar, and key bindings, reuse a single command instance. This example assumes the view has a `Window` named `window`, a `MenuItem` named `saveItem`, and a `Button` named `saveButton`.

```csharp
if (context.Commands.Find(IdeCommandId.Save) is { } save)
{
  saveItem.Command = save;
  saveButton.Command = save;
  window.KeyBindings.Add(new Avalonia.Input.KeyBinding
  {
    Gesture = Avalonia.Input.KeyGesture.Parse("Ctrl+S"),
    Command = save,
  });
}
```

Zero IDE already binds Ctrl+S in its main window. Use this example in a separate window or choose an unused gesture. The manifest registers a Tools entry. Toolbar placement and keyboard gestures belong to the owning view.

## Built-in command IDs

Use the SDK constants in C# and the corresponding string IDs in manifests.

| SDK constant | Command ID |
| --- | --- |
| `IdeCommandId.New` | `Zero.Ide.File.New` |
| `IdeCommandId.NewProject` | `Zero.Ide.File.NewProject` |
| `IdeCommandId.Open` | `Zero.Ide.File.Open` |
| `IdeCommandId.OpenFolder` | `Zero.Ide.File.OpenFolder` |
| `IdeCommandId.Save` | `Zero.Ide.File.Save` |
| `IdeCommandId.SaveAs` | `Zero.Ide.File.SaveAs` |
| `IdeCommandId.SaveAll` | `Zero.Ide.File.SaveAll` |
| `IdeCommandId.CloseDocument` | `Zero.Ide.File.CloseDocument` |
| `IdeCommandId.CloseFolder` | `Zero.Ide.File.CloseFolder` |
| `IdeCommandId.CloseSolution` | `Zero.Ide.File.CloseSolution` |
| `IdeCommandId.SaveFolderAsSolution` | `Zero.Ide.File.SaveFolderAsSolution` |
| `IdeCommandId.SaveSelectedManifest` | `Zero.Ide.File.SaveSelectedManifest` |
| `IdeCommandId.SaveSolutionAs` | `Zero.Ide.File.SaveSolutionAs` |
| `IdeCommandId.Exit` | `Zero.Ide.File.Exit` |
| `IdeCommandId.BuildOutput` | `Zero.Ide.View.BuildOutput` |
| `IdeCommandId.ShowSolutionExplorer` | `Zero.Ide.View.ShowSolutionExplorer` |
| `IdeCommandId.Build` | `Zero.Ide.Build.Build` |
| `IdeCommandId.Rebuild` | `Zero.Ide.Build.Rebuild` |
| `IdeCommandId.Clean` | `Zero.Ide.Build.Clean` |
| `IdeCommandId.BuildAndRun` | `Zero.Ide.Build.BuildAndRun` |
| `IdeCommandId.Start` | `Zero.Ide.Debug.Start` |
| `IdeCommandId.DebugContinue` | `Zero.Ide.Debug.Continue` |
| `IdeCommandId.DebugPlayPause` | `Zero.Ide.Debug.PlayPause` |
| `IdeCommandId.DebugStepOver` | `Zero.Ide.Debug.StepOver` |
| `IdeCommandId.DebugStop` | `Zero.Ide.Debug.Stop` |
| `IdeCommandId.ToggleBreakpoint` | `Zero.Ide.Debug.ToggleBreakpoint` |
| `IdeCommandId.Options` | `Zero.Ide.Tools.Options` |
| `IdeCommandId.ThemeCoolSlate` | `Zero.Ide.Tools.ThemeCoolSlate` |
| `IdeCommandId.ThemeDark` | `Zero.Ide.Tools.ThemeDark` |
| `IdeCommandId.ThemeLight` | `Zero.Ide.Tools.ThemeLight` |
| `IdeCommandId.ThemeSystem` | `Zero.Ide.Tools.ThemeSystem` |
| `IdeCommandId.About` | `Zero.Ide.Help.About` |
| `IdeCommandId.CheckForUpdates` | `Zero.Ide.Help.CheckForUpdates` |

## Bundled add-in commands

| Command ID | Action |
| --- | --- |
| `Zero.Ide.Git.ShowStatus` | Show or refresh the Git panel. |
| `Zero.Ide.Sample.ShowBuildMonitor` | Show the sample Build Monitor panel. |

These IDs are available when their add-ins are loaded. See the [Git manifest](../../source/Addins/Zero.Ide.Addins.Git/Git.addin.xml) and [sample manifest](../../source/Addins/Zero.Ide.Addins.Sample/Sample.addin.xml).
