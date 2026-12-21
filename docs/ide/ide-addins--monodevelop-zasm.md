# MonoDevelop Zero Assembly

## Overview

The following is an example for Zero Assembly with intelliSense and syntax highlighting in MonoDevelop 7.8.4.1.  It creates the, "Zero Assembly Language" of the file extension, `.zasm`.

## Language .addin.xml

Save this as `ZeroAssemblyLanguage.addin.xml`. It registers `.zasm` as **Zero Assembly Language**, loads a syntax grammar, and connects a C# completion provider.

The MonoDevelop 7.8.4.1 release declares `7.8.4` as its internal add-in version, so use `7.8.4` in the dependency entries. [Version configuration](https://github.com/mono/monodevelop/blob/monodevelop-7.8.4.1/version.config) · [F# registration example](https://github.com/mono/monodevelop/blob/monodevelop-7.8.4.1/main/external/fsharpbinding/MonoDevelop.FSharpBinding/FSharpBinding.addin.xml#L113)

```xml
<Addin id="ZeroAssemblyLanguage"
       name="Zero Assembly Language"
       version="1.0">
  <Runtime>
    <Import assembly="ZeroAssemblyLanguage.dll" />
    <Import file="ZeroAssembly.sublime-syntax" />
  </Runtime>

  <Dependencies>
    <Addin id="MonoDevelop.Core" version="7.8.4" />
    <Addin id="MonoDevelop.Ide" version="7.8.4" />
  </Dependencies>

  <Extension path="/MonoDevelop/Core/MimeTypes">
    <MimeType id="text/x-zasm"
              _description="Zero Assembly Language"
              isText="true">
      <File pattern="*.zasm" />
    </MimeType>
  </Extension>

  <Extension path="/MonoDevelop/ProjectModel/LanguageBindings">
    <LanguageBinding id="Zero Assembly Language"
                     extensions=".zasm"
                     singleLineCommentTag=";" />
  </Extension>

  <Extension path="/MonoDevelop/Ide/TextEditorExtensions">
    <Class fileExtensions=".zasm"
           class="ZeroAssemblyLanguage.ZasmCompletion" />
  </Extension>

  <Extension path="/MonoDevelop/Ide/Editor/Bundles">
    <Bundle file="ZeroAssembly.sublime-syntax" />
  </Extension>
</Addin>
```

Put `ZeroAssembly.sublime-syntax` beside the manifest. This starter grammar assumes `;` line comments and uses `mov`, `add`, `sub`, `jmp`, and `ret` as example mnemonics. Replace those with the rules for your dialect. [Bundled assembly grammar](https://github.com/mono/monodevelop/blob/monodevelop-7.8.4.1/main/src/core/MonoDevelop.Ide/MonoDevelop.Ide.Editor.Highlighting/syntaxes/IL/IL.sublime-syntax#L28)

```yaml
%YAML 1.2
---
name: Zero Assembly Language
file_extensions:
  - zasm
scope: source.zasm
contexts:
  main:
    - match: ';.*$'
      scope: comment.line.semicolon.zasm
    - match: '\b(?i:mov|add|sub|jmp|ret)\b'
      scope: keyword.control.zasm
    - match: '\b(?:0[xX][0-9A-Fa-f]+|[0-9]+)\b'
      scope: constant.numeric.zasm
```

Compile this provider into `ZeroAssemblyLanguage.dll` against the MonoDevelop assemblies from your 7.8.4.1 build. It supplies a fixed list of mnemonic suggestions through the editor’s completion API. [Completion API](https://github.com/mono/monodevelop/blob/monodevelop-7.8.4.1/main/src/core/MonoDevelop.Ide/MonoDevelop.Ide.Editor.Extension/CompletionTextEditorExtension.cs#L596)

```csharp
using System.Threading;
using System.Threading.Tasks;
using MonoDevelop.Ide.CodeCompletion;
using MonoDevelop.Ide.Editor.Extension;

namespace ZeroAssemblyLanguage
{
    public sealed class ZasmCompletion : CompletionTextEditorExtension
    {
        public override Task<ICompletionDataList> HandleCodeCompletionAsync(
            CodeCompletionContext context,
            CompletionTriggerInfo triggerInfo,
            CancellationToken token)
        {
            var items = new CompletionDataList();
            foreach (var mnemonic in new[] { "mov", "add", "sub", "jmp", "ret" })
                items.Add(new CompletionData(mnemonic));

            return Task.FromResult<ICompletionDataList>(items);
        }
    }
}
```

Once the add-in is loaded, open a `.zasm` file and invoke **Show Code Completion**. A line such as `mov r0, 0x2A ; example` gives you a quick check for mnemonic, number, and comment highlighting. I checked the declarations against the 7.8.4.1 source. The sample hasn’t been built or loaded in the IDE.

## References

* Full [MonoDevelop Extension Endpoints](ide-addins--monodevelop.md).