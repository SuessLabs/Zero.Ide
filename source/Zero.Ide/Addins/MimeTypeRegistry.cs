// Copyright Xeno Innovations, Inc. 2026
// See the LICENSE file in the project root for more information.

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Enumeration;
using System.Net.Http.Headers;
using Lite.Addins;

namespace Zero.Ide.Addins;

/// <summary>Declares a MIME type and the filename patterns it recognizes.</summary>
[ExtensionNodeChild(typeof(MimeTypeFileNode), "File")]
public sealed class MimeTypeNode : ExtensionNode
{
  [NodeAttribute("baseType")]
  public string BaseType { get; private set; } = string.Empty;

  [NodeAttribute("description")]
  public string Description { get; private set; } = string.Empty;

  [NodeAttribute("isText")]
  public bool IsText { get; private set; }
}

/// <summary>Declares one filename pattern for a MIME type.</summary>
public sealed class MimeTypeFileNode : ExtensionNode
{
  [NodeAttribute("pattern", true)]
  public string Pattern { get; private set; } = string.Empty;
}

internal sealed record MimeTypeRegistration(string Id, string Description, bool IsText, IReadOnlyList<string> Patterns);

internal sealed class MimeTypeRegistry
{
  private const string ApplicationXml = "application/xml";
  private const string PlainText = "text/plain";
  private readonly Dictionary<string, string> _baseTypes = new(StringComparer.OrdinalIgnoreCase);

  internal MimeTypeRegistry(IEnumerable<MimeTypeNode> nodes)
  {
    var types = new List<MimeTypeRegistration>();
    var implicitTextTypes = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
    foreach (var node in nodes)
    {
      if (!IsValidMimeType(node.Id))
      {
        Trace.TraceWarning($"Ignoring invalid add-in MIME type '{node.Id}'.");
        continue;
      }

      var baseType = node.BaseType.Trim();
      if (baseType.Length > 0)
      {
        if (IsValidMimeType(baseType))
          _baseTypes.TryAdd(node.Id, baseType);
        else
          Trace.TraceWarning($"Ignoring invalid base MIME type '{baseType}' for '{node.Id}'.");
      }
      else if (node.IsText && !HasXmlSuffix(node.Id) &&
               !string.Equals(node.Id, PlainText, StringComparison.OrdinalIgnoreCase))
      {
        implicitTextTypes.Add(node.Id);
      }

      var patterns = new List<string>();
      var seenPatterns = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
      foreach (var child in node.GetChildNodes())
      {
        if (child is not MimeTypeFileNode file)
          continue;

        var pattern = file.Pattern.Trim();
        if (pattern.Length == 0 || pattern.IndexOfAny(['/', '\\', ':', '|', '<', '>', '"']) >= 0)
        {
          Trace.TraceWarning($"Ignoring invalid filename pattern '{file.Pattern}' for '{node.Id}'.");
          continue;
        }

        if (seenPatterns.Add(pattern))
          patterns.Add(pattern);
      }

      if (patterns.Count > 0)
      {
        var description = string.IsNullOrWhiteSpace(node.Description) ? node.Id : node.Description;
        types.Add(new MimeTypeRegistration(node.Id, description, node.IsText, patterns.AsReadOnly()));
      }
    }

    foreach (var textType in implicitTextTypes)
      _baseTypes.TryAdd(textType, PlainText);

    Types = types.AsReadOnly();
  }

  internal IReadOnlyList<MimeTypeRegistration> Types { get; }

  /// <summary>Enumerates the MIME ID and its parents, nearest first.</summary>
  internal IEnumerable<string> GetInheritanceChain(string mimeType)
  {
    yield return mimeType;
    var parent = GetBaseType(mimeType);
    if (parent is null)
      yield break;

    var visited = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { mimeType };
    while (parent is not null && visited.Add(parent))
    {
      yield return parent;
      parent = GetBaseType(parent);
    }
  }

  private string? GetBaseType(string mimeType) =>
    _baseTypes.GetValueOrDefault(mimeType) ?? (HasXmlSuffix(mimeType) ? ApplicationXml : null);

  private static bool HasXmlSuffix(string mimeType) => mimeType.EndsWith("+xml", StringComparison.OrdinalIgnoreCase);

  private static bool IsValidMimeType(string value) =>
    MediaTypeHeaderValue.TryParse(value, out var mimeType) && mimeType.Parameters.Count == 0 && !value.Contains('*');

  /// <summary>Matches a filename using exact names first and then the most specific wildcard pattern.</summary>
  internal MimeTypeRegistration? FindForFile(string path)
  {
    var filename = Path.GetFileName(path);
    MimeTypeRegistration? best = null;
    var bestSpecificity = -1;

    foreach (var type in Types)
    {
      foreach (var pattern in type.Patterns)
      {
        var specificity = pattern.Length - pattern.AsSpan().Count('*') - pattern.AsSpan().Count('?');
        if (specificity == pattern.Length && string.Equals(pattern, filename, StringComparison.OrdinalIgnoreCase))
          return type;

        if (specificity > bestSpecificity && FileSystemName.MatchesSimpleExpression(pattern, filename))
        {
          best = type;
          bestSpecificity = specificity;
        }
      }
    }

    return best;
  }
}
