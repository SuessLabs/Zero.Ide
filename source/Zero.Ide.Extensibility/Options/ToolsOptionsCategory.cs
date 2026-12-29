// Copyright Xeno Innovations, Inc. 2026
// See the LICENSE file in the project root for more information.

using System;
using System.Collections.Generic;

namespace Zero.Ide.Extensibility.Options;

/// <summary>Stable parent keys for <see cref="IOptionsPageProvider.ParentCategory"/> and Options navigation.</summary>
public static class ToolsOptionsCategory
{
  /// <summary>Debugger settings.</summary>
  public const string Debugging = "debugging";

  /// <summary>IDE behavior and workspace preferences.</summary>
  public const string Environment = "environment";

  /// <summary>Language support, including compilers, interpreters, and scripting tools.</summary>
  public const string Languages = "languages";

  /// <summary>Settings outside the more specific categories.</summary>
  public const string Other = "other";

  /// <summary>Project and solution settings.</summary>
  public const string Projects = "projects";

  /// <summary>Editor appearance, formatting, and editing behavior.</summary>
  public const string TextEditor = "editor";

  /// <summary>Source control providers and repository preferences.</summary>
  public const string VersionControl = "version-control";

  /// <summary>Gets the standard keys and display titles in Options tree order.</summary>
  public static IReadOnlyList<(string Key, string Title)> Standard { get; } =
  [
    (Environment, "Environment"),
    (Projects, "Projects"),
    (TextEditor, "Text Editor"),
    (Languages, "Languages"),
    (Debugging, "Debugging"),
    (VersionControl, "Version Control"),
    (Other, "Other"),
  ];

  /// <summary>Resolves standard keys, display titles, and the legacy Compilers group.</summary>
  /// <param name="category">The parent key or title supplied by an add-in.</param>
  /// <returns>The standard key, the custom title, or an empty string for a top-level page.</returns>
  public static string ResolveKey(string? category)
  {
    var value = category?.Trim() ?? string.Empty;
    if (value.Equals("Compilers", StringComparison.OrdinalIgnoreCase))
      return Languages;

    foreach (var (key, title) in Standard)
      if (value.Equals(key, StringComparison.OrdinalIgnoreCase) || value.Equals(title, StringComparison.OrdinalIgnoreCase))
        return key;

    return value;
  }
}
