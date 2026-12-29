// Copyright Xeno Innovations, Inc. 2026
// See the LICENSE file in the project root for more information.

using System;
using System.Linq;
using System.Xml.Linq;
using AvaloniaEdit.Document;
using AvaloniaEdit.Highlighting;
using Zero.Ide.Addins;
using Zero.Ide.Extensibility.Editor;
using Zero.Ide.Highlighting;

namespace Zero.Ide.Tests.Syntax;

[TestClass]
public class NsisHighlightingTests
{
  [TestMethod]
  [DataRow("setup.nsi", StringComparison.OrdinalIgnoreCase)]
  [DataRow("shared.nsh", StringComparison.OrdinalIgnoreCase)]
  [DataRow("script.nsl", StringComparison.Ordinal)]
  public void CompletionAndHighlightingShareInstructions(string file, StringComparison comparison)
  {
    var host = AddinHost.Default;
    var provider = host.GetEditorIntelliSenseProviderForFile(file);
    var bundle = host.GetEditorSyntaxBundleForFile(file);
    Assert.IsNotNull(provider);
    Assert.IsNotNull(bundle);

    var completion = provider.GetCompletions(new EditorIntelliSenseQuery("Mes", 3, [], false));
    Assert.IsNotNull(completion);
    Assert.AreEqual(comparison, completion.TextComparison);
    Assert.Contains(item => item.Text == "MessageBox", completion.Items);

    foreach (var dark in new[] { false, true })
    {
      using var reader = bundle.OpenSyntax(dark);
      var grammar = XElement.Load(reader);
      var ns = grammar.Name.Namespace;
      var color = grammar.Elements(ns + "Color").Single(c => (string?)c.Attribute("name") == "Instruction");
      Assert.AreEqual(dark ? "#569CD6" : "#0000FF", (string?)color.Attribute("foreground"));

      var words = grammar.Descendants(ns + "Word").Select(w => w.Value).ToArray();
      Assert.ContainsSingle(w => w == "MessageBox", words);
      foreach (var item in completion.Items.Where(i => char.IsLetter(i.Text[0])))
        Assert.Contains(item.Text, words);
    }
  }

  [TestMethod]
  [DataRow("setup.nsi", "messagebox MB_OK hello", "messagebox", "Instruction")]
  [DataRow("shared.nsh", "!include common.nsh", "!include", "Directive")]
  [DataRow("shared.nsh", "#define EXAMPLE", "#define", "Comment")]
  [DataRow("setup.nsi", "DetailPrint $INSTDIR", "$INSTDIR", "Variable")]
  [DataRow("setup.nsi", """DetailPrint "hello $\"; world" """, "world", "String")]
  [DataRow("setup.nsi", "/* start\nMessageBox\n*/", "MessageBox", "Comment")]
  [DataRow("script.nsl", "#define EXAMPLE", "#define", "Directive")]
  [DataRow("script.nsl", "// function", "function", "Comment")]
  [DataRow("script.nsl", "function main", "function", "Instruction")]
  [DataRow("script.nsl", "FUNCTION main", "FUNCTION", null)]
  [DataRow("script.nsl", "MessageBox", "MessageBox", "Instruction")]
  [DataRow("script.nsl", """ "hello \"// world" """, "world", "String")]
  public void HighlightsTokensInBothThemes(string file, string source, string token, string? expected)
  {
    var bundle = AddinHost.Default.GetEditorSyntaxBundleForFile(file);
    Assert.IsInstanceOfType<XshdSyntaxBundle>(bundle);
    foreach (var dark in new[] { true, false })
    {
      var document = new TextDocument(source);
      var definition = EditorHighlighting.GetDefinition(bundle, dark);
      Assert.IsNotNull(definition);

      using var highlighter = new DocumentHighlighter(document, definition);
      var offset = source.IndexOf(token, StringComparison.Ordinal);
      var line = highlighter.HighlightLine(document.GetLineByOffset(offset).LineNumber);
      var section = line.Sections.LastOrDefault(s => s.Offset <= offset && offset < s.Offset + s.Length);
      Assert.AreEqual(expected, section?.Color.Name);
    }
  }
}
