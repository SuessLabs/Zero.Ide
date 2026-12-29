// Copyright Xeno Innovations, Inc. 2026
// See the LICENSE file in the project root for more information.

using System;
using System.Collections.Generic;
using System.IO;
using System.Xml.Linq;
using Zero.Ide.Extensibility.Build;

namespace Zero.Ide.Services.Projects;

/// <summary>Reads named build configurations and validates their launch settings.</summary>
internal static class ProjectConfigurations
{
  private const string ArgumentsAttribute = "Arguments";
  private const string ConfigurationElement = "Configuration";
  private const string DebugSymbolsAttribute = "DebugSymbols";
  private const string EnvironmentAttribute = "Environment";
  private const string NameAttribute = "Name";
  private const string OutputFolderAttribute = "OutputFolder";
  private const string OutputNameAttribute = "OutputName";
  private const string WorkingDirectoryAttribute = "WorkingDirectory";

  /// <summary>Parses one environment assignment per line using platform-specific name comparison.</summary>
  /// <param name="text">Environment entries in NAME=value form.</param>
  /// <returns>The unique variable names and their values.</returns>
  /// <exception cref="InvalidDataException">An entry lacks a name or separator, or repeats a name.</exception>
  internal static Dictionary<string, string> ParseEnvironment(string text)
  {
    var result = new Dictionary<string, string>(OperatingSystem.IsWindows() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal);
    foreach (var line in text.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries))
    {
      var equals = line.IndexOf('=');
      if (equals < 1 || string.IsNullOrWhiteSpace(line[..equals]) || !result.TryAdd(line[..equals].Trim(), line[(equals + 1)..]))
        throw new InvalidDataException("Enter one unique NAME=value per line.");
    }

    return result;
  }

  /// <summary>Combines the built-in Debug and Release defaults with named project configurations.</summary>
  /// <param name="root">Project XML containing the configuration declarations.</param>
  /// <param name="directory">Project directory used to resolve relative working directories.</param>
  /// <param name="defaults">Base compiler inputs for configurations without overrides.</param>
  /// <returns>Build options keyed by case-sensitive configuration name.</returns>
  /// <exception cref="InvalidDataException">A configuration name, output name or environment entry is invalid.</exception>
  internal static Dictionary<string, ProjectBuildOptions> Read(XElement root, string directory, ProjectBuildOptions defaults)
  {
    var result = new Dictionary<string, ProjectBuildOptions>(StringComparer.Ordinal)
    {
      [BuildConstants.DebugConfiguration] = defaults,
      [BuildConstants.ReleaseConfiguration] = defaults,
    };

    var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

    foreach (var element in root.Elements(ConfigurationElement))
    {
      var name = (string?)element.Attribute(NameAttribute) ?? "";
      if (!BuildConstants.IsValidName(name) || !seen.Add(name) ||
          (!BuildConstants.IsSupportedConfiguration(name) && (name.Equals("Debug", StringComparison.OrdinalIgnoreCase) ||
          name.Equals("Release", StringComparison.OrdinalIgnoreCase))))
      {
        throw new InvalidDataException($"Invalid or duplicate configuration '{name}'.");
      }

      var properties = new Dictionary<string, string>();
      foreach (var attribute in element.Attributes())
        if (attribute.Name != NameAttribute)
          properties.Add(attribute.Name.ToString(), attribute.Value);

      var working = (string?)element.Attribute(WorkingDirectoryAttribute);
      foreach (var key in new[] { OutputNameAttribute, OutputFolderAttribute })
        if (properties.TryGetValue(key, out var value) && !BuildConstants.IsValidName(value))
          throw new InvalidDataException($"Invalid {key} for '{name}'. Use a simple name without path separators or an extension.");

      result[name] = defaults with
      {
        Properties = properties,
        DebugSymbols = (bool?)element.Attribute(DebugSymbolsAttribute),
        Arguments = (string?)element.Attribute(ArgumentsAttribute) ?? "",
        WorkingDirectory = string.IsNullOrWhiteSpace(working) ? null : Path.GetFullPath(working, directory),
        EnvironmentVariables = ParseEnvironment((string?)element.Attribute(EnvironmentAttribute) ?? ""),
      };
    }

    return result;
  }
}
