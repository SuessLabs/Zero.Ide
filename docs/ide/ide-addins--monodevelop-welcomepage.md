# Zero IDE Welcome Page add-in

Register an `IWelcomePageProvider` at
`/Zero/Ide/TypeExtensions/Zero.Ide.Extensibility.IWelcomePageProvider` to supply the
Welcome Page heading and introduction. Zero IDE uses the first provider that
supplies a page and falls back to its built-in welcome content. The IDE supplies
the tab and the New File, Open File, and Open Folder actions.

The provider selection follows the MonoDevelop 7.8.4.1 Welcome Page example.
[MonoDevelop provider selection](https://github.com/mono/monodevelop/blob/monodevelop-7.8.4.1/main/src/core/MonoDevelop.Ide/MonoDevelop.Ide.WelcomePage/WelcomePageService.cs#L62)

## Register the provider

The bundled ZeroCompiler add-in declares this contribution inside
`ZeroCompiler.addin.xml`. It shares the assembly and `Zero.Ide` dependency
used by the compiler and editor providers.

```xml
<Extension path="/Zero/Ide/TypeExtensions/Zero.Ide.Extensibility.IWelcomePageProvider">
  <Type id="Zero.Ide.WelcomePage.Zasm"
        class="Zero.Ide.Addins.ZeroCompiler.ZasmWelcomePageProvider" />
</Extension>
```

The provider uses the `Zero.Ide.Extensibility` SDK.

```csharp
using Zero.Ide.Extensibility;

namespace Zero.Ide.Addins.ZeroCompiler;

public sealed class ZasmWelcomePageProvider : IWelcomePageProvider
{
  public IdeWelcomePage CreatePage() => new(
    "Welcome to Zero Assembly Language",
    "Use Ctrl+Space in a .zasm or .zh file for instruction and operand suggestions.");
}
```

The Welcome Page opens at startup. Close its tab or reopen it from
**View → Welcome Page**. To order another provider ahead of the bundled one,
set `insertbefore="Zero.Ide.WelcomePage.Zasm"` on its `Type` node.
