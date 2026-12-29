// Copyright Xeno Innovations, Inc. 2026
// See the LICENSE file in the project root for more information.

using System.Collections.Generic;
using System.Reflection;
using System.Xml.Linq;
using Zero.Assembly;
using Zero.Ide.Extensibility.Editor;

namespace Zero.Ide.Addins.ZeroLanguage;

/// <summary>Provides the ZASM and Zero header grammar for the editor.</summary>
public sealed class ZasmHighlighting()
  : XshdSyntaxBundle("Zasm.xshd", ZeroProjectBinding.Assembly, ZeroProjectBinding.Header)
{
  /// <inheritdoc />
  protected override void ConfigureSyntax(XElement syntax) => AddKeywords(syntax, "Instruction", CompilerInstructions());

  private static IEnumerable<string> CompilerInstructions()
  {
    foreach (var field in typeof(Mnemonic).GetFields(BindingFlags.Public | BindingFlags.Static))
    {
      if (!field.IsLiteral || field.FieldType != typeof(string))
        continue;

      // The grammar highlights data definitions separately.
      var word = (string)field.GetRawConstantValue()!;
      if (word is not (Mnemonic.DB or Mnemonic.DW or Mnemonic.DD or Mnemonic.DQ))
        yield return word;
    }
  }
}
