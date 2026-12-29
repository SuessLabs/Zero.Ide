// Copyright Xeno Innovations, Inc. 2026
// See the LICENSE file in the project root for more information.

using System;
using System.Xml.Linq;

namespace Zero.Ide.Extensibility.Dialogs;

/// <summary>The host supplies an isolated XML draft for each validation and apply pass.</summary>
public sealed class ProjectPropertiesContext(string projectPath, XElement project, string? configuration, Action changed)
{
  public string? Configuration { get; } = configuration;
  public string? Error { get; set; }
  public XElement Project { get; set; } = project;
  public string ProjectPath { get; } = projectPath;

  public XElement Settings
  {
    get
    {
      if (Configuration is null)
        return Project;

      foreach (var item in Project.Elements("Configuration"))
        if ((string?)item.Attribute("Name") == Configuration)
          return item;

      throw new InvalidOperationException("The configuration is missing from the project draft.");
    }
  }

  public void MarkChanged() => changed();
}
