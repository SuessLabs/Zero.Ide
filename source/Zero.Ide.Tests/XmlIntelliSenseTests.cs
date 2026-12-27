// Copyright Xeno Innovations, Inc. 2026
// See the LICENSE file in the project root for more information.

using System.Linq;
using Zero.Ide.Extensibility;
using Zero.Ide.IntelliSense;

namespace Zero.Ide.Tests;

[TestClass]
public class XmlIntelliSenseTests
{
  [TestMethod]
  public void ClosingTagUsesOpenElementAtDocumentOffset()
  {
    var list = Complete("<root>\n<p:item><leaf a='>'/><!-- <fake> --><![CDATA[<fake>]]>\n</|\n</");
    Assert.IsNotNull(list);
    Assert.AreEqual("p:item", list.Items.Single().Text);
    Assert.IsTrue(list.TriggerOnEmptyPrefix);
  }

  [TestMethod]
  public void ElementCompletionReplacesWholeName()
  {
    var list = Complete("<root><p:it|em/><p:item/></root>");
    Assert.IsNotNull(list);
    Assert.AreEqual(new EditorLineSpan(7, 6), list.Range);
    Assert.IsTrue(list.Items.Any(item => item.Text == "p:item"));
  }

  [TestMethod]
  public void AttributeSuggestionsRespectElementAndExistingAttributes()
  {
    var list = Complete("<root><item id='1' p:name='a'/><other size='2'/><item\n id='3' p:|/></root>");
    Assert.IsNotNull(list);
    Assert.IsTrue(list.Items.Any(item => item.Text == "p:name"));
    Assert.IsFalse(list.Items.Any(item => item.Text is "id" or "size"));
  }

  [TestMethod]
  public void EntityCompletionPreservesAmpersandAndReplacesSemicolon()
  {
    var list = Complete("<a x='&am|p;'/>");
    Assert.IsNotNull(list);
    Assert.AreEqual(new EditorLineSpan(7, 4), list.Range);
    Assert.IsTrue(list.Items.Any(item => item.Text == "amp;"));
  }

  [TestMethod]
  [DataRow("<root><!-- <| -->")]
  [DataRow("<root><![CDATA[&|]]>")]
  [DataRow("<root a='some |text'>")]
  [DataRow("<root>some |text")]
  [DataRow("<root/> </|")]
  public void IgnoresUnsupportedContexts(string text) => Assert.IsNull(Complete(text));

  private static EditorCompletionList? Complete(string marked)
  {
    var offset = marked.IndexOf('|');
    var text = marked.Remove(offset, 1);
    var start = text.LastIndexOf('\n', offset - 1) + 1;
    var line = text[start..].Split('\n')[0];
    return new XmlIntelliSenseProvider().GetCompletions(new EditorIntelliSenseQuery(line, offset - start, [], false)
    {
      DocumentText = text,
      DocumentOffset = offset,
    });
  }
}
