// Copyright Xeno Innovations, Inc. 2026
// See the LICENSE file in the project root for more information.

using System;
using System.Collections.Generic;
using System.Xml;
using System.Xml.Linq;

namespace Zero.Ide.Extensibility.Editor;

/// <summary>Loads an embedded XSHD grammar and prepares a separate definition for each editor theme.</summary>
/// <param name="resourceName">Resource name relative to the concrete bundle's namespace.</param>
/// <param name="fileExtensions">Supported file extensions, including their leading dots.</param>
public abstract class XshdSyntaxBundle(string resourceName, params string[] fileExtensions) : IEditorSyntaxBundle
{
  private static readonly XNamespace Xshd = "http://icsharpcode.net/sharpdevelop/syntaxdefinition/2008";

  /// <inheritdoc />
  public IReadOnlyList<string> FileExtensions { get; } = Array.AsReadOnly(fileExtensions);

  /// <summary>Opens a fresh copy of the embedded grammar with theme-specific colors.</summary>
  /// <param name="darkTheme">True for a dark editor background, false for a light background.</param>
  /// <returns>A reader over the prepared syntax definition. The caller must dispose it.</returns>
  public XmlReader OpenSyntax(bool darkTheme)
  {
    var type = GetType();
    using var stream = type.Assembly.GetManifestResourceStream(type, resourceName)
      ?? throw new InvalidOperationException($"Missing embedded syntax resource '{resourceName}' for {type.FullName}.");

    var syntax = XElement.Load(stream);
    if (syntax.Name != Xshd + "SyntaxDefinition")
      throw new InvalidOperationException($"Expected an XSHD SyntaxDefinition in '{resourceName}'.");

    ConfigureSyntax(syntax);

    if (!darkTheme)
    {
      foreach (var color in syntax.Elements(Xshd + "Color"))
        if (color.Attribute("name") is { } name && GetLightForeground(name.Value) is { } foreground)
          color.SetAttributeValue("foreground", foreground);
    }

    return syntax.CreateReader();
  }

  /// <summary>Merges words into one keyword group using its rule set's case sensitivity.</summary>
  /// <param name="syntax">The root SyntaxDefinition element.</param>
  /// <param name="color">The color identifying the target Keywords element.</param>
  /// <param name="words">Additional keywords supplied by the language add-in.</param>
  /// <exception cref="InvalidOperationException">The target group is missing or ambiguous.</exception>
  protected static void AddKeywords(XElement syntax, string color, IEnumerable<string> words)
  {
    XElement? group = null;
    foreach (var candidate in syntax.Descendants(Xshd + "Keywords"))
    {
      if ((string?)candidate.Attribute("color") != color)
        continue;

      if (group is not null)
        throw new InvalidOperationException($"Multiple XSHD keyword groups use '{color}'.");

      group = candidate;
    }

    if (group is null)
      throw new InvalidOperationException($"Missing XSHD keyword group '{color}'.");

    var ignoreCase = (bool?)group.Parent?.Attribute("ignoreCase") ?? false;
    var seen = new HashSet<string>(ignoreCase ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal);
    foreach (var word in group.Elements(Xshd + "Word"))
      seen.Add(word.Value);

    foreach (var word in words)
      if (seen.Add(word))
        group.Add(new XElement(Xshd + "Word", word));
  }

  /// <summary>Customizes a fresh grammar before theme colors are applied.</summary>
  /// <param name="syntax">The root SyntaxDefinition element.</param>
  protected virtual void ConfigureSyntax(XElement syntax)
  {
  }

  /// <summary>Maps standard color names to light-theme foregrounds.</summary>
  /// <param name="name">The XSHD color name.</param>
  /// <returns>A light-theme color, or null to preserve the embedded foreground.</returns>
  protected virtual string? GetLightForeground(string name) => name switch
  {
    "Comment" => "#39712D",
    "String" => "#9C2F16",
    "Directive" => "#7A238C",
    "Instruction" => "#0000FF",
    "Register" or "Variable" => "#0066CC",
    "Number" => "#14664E",
    "Label" or "Target" => "#795E26",
    "Data" => "#006F63",
    _ => null,
  };
}
