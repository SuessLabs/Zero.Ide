// Copyright Xeno Innovations, Inc. 2026
// See the LICENSE file in the project root for more information.

using System.Xml.Linq;
using Zero.Ide.Extensibility.Editor;

namespace Zero.Ide.Addins.NsisLanguage;

/// <summary>Highlights NSIS scripts and headers with the MakeNSIS command catalogue.</summary>
public sealed class NsisHighlighting()
  : XshdSyntaxBundle("Nsis.xshd", NsisProjectBinding.Script, NsisProjectBinding.Header)
{
  /// <inheritdoc />
  protected override void ConfigureSyntax(XElement syntax) =>
    AddKeywords(syntax, "Instruction", NsisInstructions.Keywords(NsisInstructions.Commands));
}

/// <summary>Highlights nsL source using its own case-sensitive grammar and keyword set.</summary>
public sealed class NslHighlighting() : XshdSyntaxBundle("Nsl.xshd", NsisProjectBinding.Assembler)
{
  /// <inheritdoc />
  protected override void ConfigureSyntax(XElement syntax) =>
    AddKeywords(syntax, "Instruction", NsisInstructions.Keywords(NsisInstructions.NslCommands));
}
