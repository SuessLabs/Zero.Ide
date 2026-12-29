// Copyright Xeno Innovations, Inc. 2026
// See the LICENSE file in the project root for more information.

using System;
using System.Collections.Generic;
using System.IO;
using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Schema;

namespace Zero.Ide.IntelliSense;

/// <summary>Resolves local schema hints on the open XML elements at the caret.</summary>
internal sealed class XmlSchemaCompletions
{
  private static readonly Regex Attribute = new("""([^\s=<>]+)\s*=\s*(?:"([^"]*)"|'([^']*)')""");
  private string? _path;
  private DateTime _modified;
  private XmlSchemaSet? _schemas;

  public HashSet<string>? GetNames(string? documentPath, Stack<Match> open, Match current, bool attributes)
  {
    var ancestors = new List<Match>(open);
    ancestors.Reverse();
    if (attributes)
      ancestors.Add(current);
    if (ancestors.Count == 0)
      return null;

    var root = ancestors[0];
    if (!root.Value.Contains("SchemaLocation", StringComparison.OrdinalIgnoreCase))
      return null;

    var namespaces = new Dictionary<string, string> { ["xml"] = "http://www.w3.org/XML/1998/namespace" };
    var path = new List<XmlQualifiedName>();
    foreach (var tag in ancestors)
    {
      foreach (Match attribute in Attribute.Matches(tag.Value))
      {
        var key = attribute.Groups[1].Value;
        if (key == "xmlns")
          namespaces[""] = Value(attribute);
        else if (key.StartsWith("xmlns:", StringComparison.Ordinal))
          namespaces[key[6..]] = Value(attribute);
      }

      path.Add(Qualify(tag.Groups["tag"].Value, namespaces));
    }

    var location = FindLocation(root, path[0].Namespace);
    if (location is null || Load(documentPath, location) is not { } schemas ||
        schemas.GlobalElements[path[0]] is not XmlSchemaElement element)
      return null;

    for (var i = 1; i < path.Count; i++)
    {
      XmlSchemaElement? child = null;
      if (element.ElementSchemaType is XmlSchemaComplexType parent)
        foreach (var candidate in Children(parent.ContentTypeParticle))
          if (candidate.QualifiedName.Equals(path[i]))
          {
            child = candidate;
            break;
          }

      if (child is null)
        return null;

      element = child;
    }

    var names = new HashSet<string>(StringComparer.Ordinal);
    if (element.ElementSchemaType is not XmlSchemaComplexType type)
      return names;

    if (attributes)
    {
      foreach (XmlSchemaAttribute attribute in type.AttributeUses.Values)
        if (attribute.Use != XmlSchemaUse.Prohibited)
          AddName(attribute.QualifiedName, namespaces, true, names);
    }
    else
    {
      foreach (var child in Children(type.ContentTypeParticle))
        AddName(child.QualifiedName, namespaces, false, names);
    }

    return names;
  }

  private static string Value(Match attribute) =>
    attribute.Groups[2].Success ? attribute.Groups[2].Value : attribute.Groups[3].Value;

  private static XmlQualifiedName Qualify(string name, Dictionary<string, string> namespaces)
  {
    var colon = name.IndexOf(':');
    var prefix = colon < 0 ? "" : name[..colon];
    return new(name[(colon + 1)..], namespaces.GetValueOrDefault(prefix, ""));
  }

  private static void AddName(XmlQualifiedName name, Dictionary<string, string> namespaces,
    bool attribute, HashSet<string> names)
  {
    if (name.Namespace.Length == 0 || (!attribute && namespaces.GetValueOrDefault("") == name.Namespace))
    {
      names.Add(name.Name);
      return;
    }

    foreach (var (prefix, uri) in namespaces)
      if (prefix.Length > 0 && uri == name.Namespace)
        names.Add(prefix + ":" + name.Name);
  }

  private static string? FindLocation(Match root, string target)
  {
    var attributes = Attribute.Matches(root.Value);
    foreach (Match declaration in attributes)
    {
      var key = declaration.Groups[1].Value;
      if (!key.StartsWith("xmlns:", StringComparison.Ordinal) || Value(declaration) != XmlSchema.InstanceNamespace)
        continue;

      var hint = key[6..] + (target.Length == 0 ? ":noNamespaceSchemaLocation" : ":schemaLocation");
      foreach (Match attribute in attributes)
      {
        if (attribute.Groups[1].Value != hint)
          continue;

        var value = Value(attribute).Trim();
        if (target.Length == 0)
          return value;

        var pairs = value.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        for (var i = 0; i + 1 < pairs.Length; i += 2)
          if (pairs[i] == target)
            return pairs[i + 1];
      }
    }

    return null;
  }

  private XmlSchemaSet? Load(string? documentPath, string location)
  {
    try
    {
      if (!Uri.TryCreate(location, UriKind.Absolute, out var uri) &&
          (documentPath is null || !Path.IsPathFullyQualified(documentPath) ||
           !Uri.TryCreate(new Uri(documentPath), location, out uri)))
        return null;

      if (!uri.IsFile || uri.IsUnc || uri.Host.Length != 0)
        return null;

      var file = new FileInfo(uri.LocalPath);
      if (!file.Exists)
        return null;

      if (_path == file.FullName && _modified == file.LastWriteTimeUtc)
        return _schemas;

      using var stream = file.OpenRead();
      using var reader = XmlReader.Create(stream, new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null });
      var schemas = new XmlSchemaSet { XmlResolver = null };
      schemas.Add(null, reader);
      schemas.Compile();
      _path = file.FullName;
      _modified = file.LastWriteTimeUtc;
      _schemas = schemas;
      return schemas;
    }
    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or XmlException or
      XmlSchemaException or ArgumentException or NotSupportedException or UriFormatException)
    {
      // The document remains editable while its schema is unavailable or incomplete.
      return null;
    }
  }

  private static IEnumerable<XmlSchemaElement> Children(XmlSchemaParticle particle)
  {
    if (particle is XmlSchemaElement element)
      yield return element;
    else if (particle is XmlSchemaGroupBase group)
      foreach (XmlSchemaParticle item in group.Items)
        foreach (var child in Children(item))
          yield return child;
    else if (particle is XmlSchemaGroupRef { Particle: { } reference })
      foreach (var child in Children(reference))
        yield return child;
  }
}
