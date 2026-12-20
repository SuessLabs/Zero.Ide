// Copyright Xeno Innovations, Inc. 2026
// See the LICENSE file in the project root for more information.

using System;
using System.IO;
using System.Xml;
using System.Xml.Linq;
using Lite.Addins;

namespace Zero.Ide.Templates;

/// <summary>Locates a project or file template in its contributing add-in.</summary>
public sealed class TemplateNode : ExtensionNode
{
  /// <summary>Gets the XML file relative to the add-in manifest.</summary>
  [NodeAttribute("file", true)]
  public string FileName { get; private set; } = string.Empty;

  /// <summary>Reads a text file beside the template or the inline text of a File element.</summary>
  /// <param name="file">The file declaration in the template.</param>
  internal string Content(XElement file) => file.Attribute("src") is { } src
    ? File.ReadAllText(System.IO.Path.Combine(System.IO.Path.GetDirectoryName(Addin.GetFilePath(TemplatePath.Validate(FileName)))!, TemplatePath.Validate(src.Value)))
    : file.Value;

  /// <summary>Reads the definition without allowing external XML entities.</summary>
  internal XElement Read()
  {
    using var reader = XmlReader.Create(Addin.GetFilePath(TemplatePath.Validate(FileName)),
      new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit });
    return XElement.Load(reader);
  }
}

/// <summary>Validates portable relative paths before template files are read or generated.</summary>
internal static class TemplatePath
{
  /// <summary>Rejects traversal, absolute paths, device names and invalid filename characters.</summary>
  /// <param name="path">An expanded template path or a user-supplied name.</param>
  /// <param name="singleName">Whether subdirectories are prohibited.</param>
  internal static string Validate(string path, bool singleName = false)
  {
    path = path.Replace('\\', '/');
    if (singleName && path.Contains('/'))
      throw new InvalidDataException("Names cannot contain directory separators.");

    foreach (var part in path.Split('/'))
    {
      var stem = part.Split('.')[0].TrimEnd().ToUpperInvariant();
      if (string.IsNullOrWhiteSpace(part) || part != part.Trim() || part.EndsWith('.') ||
          part.IndexOfAny(['<', '>', ':', '"', '|', '?', '*']) >= 0 || Array.Exists(part.ToCharArray(), char.IsControl) ||
          stem is "CON" or "PRN" or "AUX" or "NUL" || part.Equals(".git", StringComparison.OrdinalIgnoreCase) ||
          (stem.Length == 4 && stem[..3] is "COM" or "LPT" && char.IsDigit(stem[3])))
        throw new InvalidDataException($"Invalid file or directory name '{part}'.");
    }

    return path;
  }
}
