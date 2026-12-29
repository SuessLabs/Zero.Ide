# Zero IDE Welcome Page add-in

Register an `IWelcomePageProvider` at
`/Zero/Ide/TypeExtensions/Zero.Ide.Extensibility.Welcome.IWelcomePageProvider` to supply the
Welcome Page heading and introduction. Zero IDE uses the first provider that
supplies a page and falls back to its built-in welcome content. The IDE supplies
the tab and the New File, Open File, and Open Folder actions.

The provider selection follows the MonoDevelop 7.8.4.1 Welcome Page example.
[MonoDevelop provider selection](https://github.com/mono/monodevelop/blob/monodevelop-7.8.4.1/main/src/core/MonoDevelop.Ide/MonoDevelop.Ide.WelcomePage/WelcomePageService.cs#L62)

## Register the provider

To enable the example in the bundled Zero Language add-in, add the following contribution to
`ZeroLanguage.addin.xml`. The provider shares the assembly and `Zero.Ide` dependency
used by the compiler and editor providers. The Sample add-in has a separate opt-in example in `Sample.addin.xml`.

```xml
<Extension path="/Zero/Ide/TypeExtensions/Zero.Ide.Extensibility.Welcome.IWelcomePageProvider">
  <Type id="Zero.Ide.WelcomePage.Zasm"
        class="Zero.Ide.Addins.ZeroLanguage.ZasmWelcomePageProvider" />
</Extension>
```

The provider uses the `Zero.Ide.Extensibility` SDK.

```csharp
using Zero.Ide.Extensibility.Welcome;

namespace Zero.Ide.Addins.ZeroLanguage;

public sealed class ZasmWelcomePageProvider : IWelcomePageProvider
{
  public IdeWelcomePage CreatePage() => new(
    "Welcome to Zero Language IDE",
    "Use Ctrl+Space in a .zasm or .zh file for instruction and operand suggestions.");
}
```

The Welcome Page opens at startup. Close its tab or reopen it from
**View → Welcome Page**. To order another provider ahead of this example,
set `insertbefore="Zero.Ide.WelcomePage.Zasm"` on its `Type` node.
