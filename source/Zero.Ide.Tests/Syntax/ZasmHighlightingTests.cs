// Copyright Xeno Innovations, Inc. 2026
// See the LICENSE file in the project root for more information.

using System;
using System.Linq;
using System.Reflection;
using AvaloniaEdit.Document;
using AvaloniaEdit.Highlighting;
using Zero.Assembly;
using Zero.Ide.Addins.ZeroLanguage;
using Zero.Ide.Highlighting;

namespace Zero.Ide.Tests.Syntax;

[TestClass]
public class ZasmHighlightingTests
{
  private static readonly ZasmHighlighting Bundle = new();

  [TestMethod]
  public void AllCompilerInstructionsRemainHighlighted()
  {
    foreach (var field in typeof(Mnemonic).GetFields(BindingFlags.Public | BindingFlags.Static))
    {
      if (!field.IsLiteral || field.FieldType != typeof(string))
        continue;

      var instruction = (string)field.GetRawConstantValue()!;
      var expected = instruction is "DB" or "DW" or "DD" or "DQ" ? "Data" : "Instruction";
      HighlightsZasmTokensInBothThemes(instruction + " eax, 1", instruction, expected);
    }
  }

  [TestMethod]
  public void BlockCommentHighlightingContinuesUntilClosingMarker()
  {
    foreach (var dark in new[] { true, false })
    {
      var document = new TextDocument("/* start\nmov eax, 42 ; // '\n*/ ret\nmov eax, 1");
      using var highlighter = new DocumentHighlighter(document, EditorHighlighting.GetDefinition(Bundle, dark)!);
      Assert.AreEqual("Comment", highlighter.HighlightLine(2).Sections[0].Color.Name);
      Assert.AreEqual("Instruction", highlighter.HighlightLine(3).Sections.Last().Color.Name);
      Assert.AreEqual("Instruction", highlighter.HighlightLine(4).Sections[0].Color.Name);
    }
  }

  [TestMethod]
  [DataRow("#TARGET linux-x64", "#TARGET", "Directive")]
  [DataRow("#import kernel32.dll, ExitProcess", "#import", "Directive")]
  [DataRow("using \"windows/kernel32.zh\"", "using", "Directive")]
  [DataRow("using \"windows/kernel32.zh\"", "windows/kernel32.zh", "String")]
  [DataRow("#TARGET linux-x64", "linux-x64", "Target")]
  [DataRow("mOv R15D, 0xFE", "mOv", "Instruction")]
  [DataRow("mOv R15D, 0xFE", "R15D", "Register")]
  [DataRow("mov ch, 0FFh", "ch", "Register")]
  [DataRow("mov rax, [rip + message]", "rip", "Register")]
  [DataRow("mov eax, 0xFE", "0xFE", "Number")]
  [DataRow("db '0b0000_1111', 0", "0b0000_1111", "String")]
  [DataRow("db '0xDEAD_BEEF', 0", "0xDEAD_BEEF", "String")]
  [DataRow("// 0b0000_1111", "0b0000_1111", "Comment")]
  [DataRow("/* 0xDEAD_BEEF */", "0xDEAD_BEEF", "Comment")]
  [DataRow("DEAD_BEEFh: ret", "DEAD_BEEFh", "Label")]
  [DataRow("mov eax, FFh", "FFh", "Number")]
  [DataRow("add esp, -42", "-42", "Number")]
  [DataRow(".loop: jnz8 .loop", ".loop", "Label")]
  [DataRow("message db 'Hello', 0", "message", "Label")]
  [DataRow("message db 'Hello', 0", "db", "Data")]
  [DataRow("; #TARGET mov eax, 42", "#TARGET", "Comment")]
  [DataRow("// #TARGET mov eax, 42", "#TARGET", "Comment")]
  [DataRow("/* #TARGET mov eax, 42 */ ret", "#TARGET", "Comment")]
  [DataRow("/* comment */ ret", "ret", "Instruction")]
  [DataRow("db 'http://example /* literal */', 0", "/*", "String")]
  [DataRow("db \"Say \"\"// /* literal */\"\"\", 0", "/*", "String")]
  [DataRow("// /* ignored", "/*", "Comment")]
  [DataRow("db 'Hello; #IMPORT', 0", "#IMPORT", "String")]
  [DataRow("db 'It''s; #TARGET', 0", "#TARGET", "String")]
  [DataRow("db \"Say \"\"hello; #IMPORT\"\"\", 0", "#IMPORT", "String")]
  [DataRow("db 'text' ; mov eax, 1", "mov", "Comment")]
  [DataRow("movable eax_value", "movable", null)]
  [DataRow("movable eax_value", "eax_value", null)]
  public void HighlightsZasmTokensInBothThemes(string text, string token, string? expectedColor)
  {
    foreach (var dark in new[] { true, false })
    {
      var document = new TextDocument(text);
      using var highlighter = new DocumentHighlighter(document, EditorHighlighting.GetDefinition(Bundle, dark)!);
      var offset = text.IndexOf(token, StringComparison.Ordinal);
      var section = highlighter.HighlightLine(1).Sections.LastOrDefault(s => s.Offset <= offset && offset < s.Offset + s.Length);
      Assert.AreEqual(expectedColor, section?.Color.Name, $"Token '{token}', dark theme: {dark}");
    }
  }

  [TestMethod]
  [DataRow("0xDEADBEEF", true)]
  [DataRow("0xDEAD_BEEF", true)]
  [DataRow("0Xdead_beef", true)]
  [DataRow("DEAD_BEEFh", true)]
  [DataRow("0BEEFh", true)]
  [DataRow("0B_EEFh", true)]
  [DataRow("0b00001111", true)]
  [DataRow("0b0000_1111", true)]
  [DataRow("0B1111_0000", true)]
  [DataRow("1000", true)]
  [DataRow("1_000", true)]
  [DataRow("-1_000", true)]
  [DataRow("+1_000", true)]
  [DataRow("0x", false)]
  [DataRow("0b", false)]
  [DataRow("0x_DEAD", false)]
  [DataRow("0b_1111", false)]
  [DataRow("0xDEAD_", false)]
  [DataRow("0b1111_", false)]
  [DataRow("0xDEAD__BEEF", false)]
  [DataRow("0b11__11", false)]
  [DataRow("0b102", false)]
  [DataRow("0xG0", false)]
  [DataRow("12__34", false)]
  [DataRow("_123", false)]
  [DataRow("123_", false)]
  [DataRow("value_0b1111", false)]
  [DataRow("value.0b1111", false)]
  [DataRow("0xDEAD_BEEF_value", false)]
  public void NumericLiteralsAreHighlightedAsWholeTokensInBothThemes(string literal, bool expected)
  {
    const string prefix = "mov eax, ";
    foreach (var dark in new[] { true, false })
    {
      var document = new TextDocument(prefix + literal);
      using var highlighter = new DocumentHighlighter(document, EditorHighlighting.GetDefinition(Bundle, dark)!);
      int numbers = 0;
      foreach (var section in highlighter.HighlightLine(1).Sections)
      {
        if (section.Color.Name != "Number")
          continue;
        numbers++;
        Assert.AreEqual(prefix.Length, section.Offset, $"Literal '{literal}', dark theme: {dark}");
        Assert.AreEqual(literal.Length, section.Length, $"Literal '{literal}', dark theme: {dark}");
      }

      Assert.AreEqual(expected ? 1 : 0, numbers, $"Literal '{literal}', dark theme: {dark}");
    }
  }

  [TestMethod]
  [DataRow("db 'unterminated")]
  [DataRow("// /* ignored")]
  [DataRow("; /* ignored")]
  public void LineCommentsAndUnterminatedStringsDoNotColorNextLine(string firstLine)
  {
    var document = new TextDocument(firstLine + "\nmov eax, 1");
    using var highlighter = new DocumentHighlighter(document, EditorHighlighting.GetDefinition(Bundle, true)!);
    Assert.AreEqual("Instruction", highlighter.HighlightLine(2).Sections[0].Color.Name);
  }
}
