// Copyright Xeno Innovations, Inc. 2026
// See the LICENSE file in the project root for more information.

using System.IO;
using System.Linq;
using Zero.Ide.Extensibility.Editor;
using Zero.Ide.IntelliSense;

namespace Zero.Ide.Tests.Syntax;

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

  [TestMethod]
  [DataRow("", "")]
  [DataRow("urn:catalog", "c:")]
  [DataRow("urn:catalog", "")]
  public void SchemaProvidesContextSpecificNames(string target, string prefix)
  {
    var directory = Directory.CreateTempSubdirectory();
    try
    {
      var path = Path.Combine(directory.FullName, "catalog.xml");
      var schemaNamespace = target.Length == 0 ? "" : $"targetNamespace='{target}' xmlns='{target}'";
      File.WriteAllText(Path.Combine(directory.FullName, "catalog.xsd"), $"""
        <xs:schema xmlns:xs="http://www.w3.org/2001/XMLSchema" {schemaNamespace} elementFormDefault="qualified">
          <xs:complexType name="BookType">
            <xs:choice>
              <xs:element name="title" type="xs:string"/>
              <xs:element name="author" type="xs:string"/>
            </xs:choice>
            <xs:attribute name="isbn" use="required"/>
            <xs:attribute name="edition"/>
          </xs:complexType>
          <xs:element name="catalog">
            <xs:complexType>
              <xs:sequence><xs:element name="book" type="BookType"/></xs:sequence>
            </xs:complexType>
          </xs:element>
        </xs:schema>
        """);
      var declaration = prefix.Length == 0 ? "xmlns" : "xmlns:c";
      var hint = target.Length == 0 ? "s:noNamespaceSchemaLocation='catalog.xsd'"
        : $"{declaration}='{target}' s:schemaLocation='urn:other other.xsd {target} catalog.xsd'";
      var root = $"<{prefix}catalog xmlns:s='http://www.w3.org/2001/XMLSchema-instance' {hint}>";
      var book = $"{root}<{prefix}book";
      Assert.AreEqual(prefix + "book", Complete(root + "<|", path)?.Items.Single().Text);
      var children = Complete(book + "><|", path);
      Assert.IsNotNull(children);
      CollectionAssert.AreEquivalent(new[] { prefix + "author", prefix + "title" },
        children.Items.Select(item => item.Text).ToArray());
      Assert.AreEqual("isbn", Complete(book + " edition='1' |", path)?.Items.Single().Text);
      Assert.IsNull(Complete(book + $"><{prefix}title><|", path));
    }
    finally
    {
      directory.Delete(true);
    }
  }

  [TestMethod]
  public void BrokenSchemaFallsBackToDocumentNames()
  {
    var directory = Directory.CreateTempSubdirectory();
    try
    {
      var path = Path.Combine(directory.FullName, "catalog.xml");
      const string xml = "<root xmlns:xsi='http://www.w3.org/2001/XMLSchema-instance' xsi:noNamespaceSchemaLocation='bad.xsd'><item/><|";
      Assert.IsTrue(Complete(xml, path)?.Items.Any(item => item.Text == "item"));
      File.WriteAllText(Path.Combine(directory.FullName, "bad.xsd"), "<broken>");
      Assert.IsTrue(Complete(xml, path)?.Items.Any(item => item.Text == "item"));
    }
    finally
    {
      directory.Delete(true);
    }
  }

  private static EditorCompletionList? Complete(string marked, string? documentPath = null)
  {
    var offset = marked.IndexOf('|');
    var text = marked.Remove(offset, 1);
    var start = text.LastIndexOf('\n', offset - 1) + 1;
    var line = text[start..].Split('\n')[0];
    return new XmlIntelliSenseProvider().GetCompletions(new EditorIntelliSenseQuery(line, offset - start, [], false)
    {
      DocumentText = text,
      DocumentPath = documentPath,
      DocumentOffset = offset,
    });
  }
}
