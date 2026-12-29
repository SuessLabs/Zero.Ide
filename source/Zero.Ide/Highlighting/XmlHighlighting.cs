// Copyright Xeno Innovations, Inc. 2026
// See the LICENSE file in the project root for more information.

using System;
using System.Collections.Generic;
using System.Xml;
using System.Xml.Linq;
using Zero.Ide.Extensibility.Editor;

namespace Zero.Ide.Highlighting;

/// <summary>Provides theme-aware highlighting for XML documents.</summary>
public sealed class XmlHighlighting : IEditorSyntaxBundle
{
  public IReadOnlyList<string> FileExtensions => [];

  public XmlReader OpenSyntax(bool darkTheme)
  {
    using var stream = typeof(XmlHighlighting).Assembly.GetManifestResourceStream("Zero.Ide.Highlighting.Xml.xshd")
      ?? throw new InvalidOperationException("The XML highlighting resource is missing.");
    var syntax = XDocument.Load(stream);

    if (!darkTheme)
    {
      XNamespace ns = "http://icsharpcode.net/sharpdevelop/syntaxdefinition/2008";
      var colors = new Dictionary<string, string>
      {
        ["Tag"] = "#005A9E",
        ["Attribute"] = "#704C00",
        ["String"] = "#9C2F16",
        ["Comment"] = "#39712D",
        ["CData"] = "#006F63",
        ["Directive"] = "#7A238C",
        ["Entity"] = "#865100",
      };

      foreach (var color in syntax.Root!.Elements(ns + "Color"))
        color.SetAttributeValue("foreground", colors[(string)color.Attribute("name")!]);
    }

    return syntax.CreateReader();
  }
}
