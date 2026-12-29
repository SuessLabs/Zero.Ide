// Copyright Xeno Innovations, Inc. 2026
// See the LICENSE file in the project root for more information.

using System;
using System.Collections.Generic;
using System.IO;
using System.Xml.Linq;
using Zero.Ide.Extensibility;
using Zero.Ide.Models;

namespace Zero.Ide.Services;

internal static class ProjectConfigurations
{
  internal static Dictionary<string, ProjectBuildOptions> Read(XElement root, string directory, ProjectBuildOptions defaults)
  {
    var result = new Dictionary<string, ProjectBuildOptions>(StringComparer.Ordinal)
    {
      [BuildConstants.DebugConfiguration] = defaults,
      [BuildConstants.ReleaseConfiguration] = defaults,
    };
    var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
    foreach (var element in root.Elements("Configuration"))
    {
      var name = (string?)element.Attribute("Name") ?? "";
      if (!BuildConstants.IsValidName(name) || !seen.Add(name) ||
          (!BuildConstants.IsSupportedConfiguration(name) && (name.Equals("Debug", StringComparison.OrdinalIgnoreCase) ||
          name.Equals("Release", StringComparison.OrdinalIgnoreCase))))
        throw new InvalidDataException($"Invalid or duplicate configuration '{name}'.");

      var properties = new Dictionary<string, string>();
      foreach (var attribute in element.Attributes())
        if (attribute.Name != "Name")
          properties.Add(attribute.Name.ToString(), attribute.Value);

      var working = (string?)element.Attribute("WorkingDirectory");
      foreach (var key in new[] { "OutputName", "OutputFolder" })
        if (properties.TryGetValue(key, out var value) && !BuildConstants.IsValidName(value))
          throw new InvalidDataException($"Invalid {key} for '{name}'. Use a simple name without path separators or an extension.");

      result[name] = defaults with
      {
        Properties = properties,
        DebugSymbols = (bool?)element.Attribute("DebugSymbols"),
        Arguments = (string?)element.Attribute("Arguments") ?? "",
        WorkingDirectory = string.IsNullOrWhiteSpace(working) ? null : Path.GetFullPath(working, directory),
        EnvironmentVariables = ParseEnvironment((string?)element.Attribute("Environment") ?? ""),
      };
    }

    return result;
  }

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
}
