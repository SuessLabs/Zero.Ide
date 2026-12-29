// Copyright Xeno Innovations, Inc. 2026
// See the LICENSE file in the project root for more information.

using System;
using System.Xml.Linq;

namespace Zero.Ide.Extensibility.Dialogs;

/// <summary>The host supplies an isolated XML draft for each validation and apply pass.</summary>
/// <param name="projectPath">Local path to the project manifest.</param>
/// <param name="project">The current XML draft.</param>
/// <param name="configuration">The selected configuration, or null for shared settings.</param>
/// <param name="changed">Callback that marks the properties tab as modified.</param>
public sealed class ProjectPropertiesContext(string projectPath, XElement project, string? configuration, Action changed)
{
  /// <summary>Gets the configuration name, or null when the settings apply to the entire project.</summary>
  public string? Configuration { get; } = configuration;
  /// <summary>Gets or sets the validation message presented when the page rejects a save.</summary>
  public string? Error { get; set; }
  /// <summary>Gets or sets the current XML draft. The host replaces this root before validation.</summary>
  public XElement Project { get; set; } = project;
  /// <summary>Gets the path to the project manifest.</summary>
  public string ProjectPath { get; } = projectPath;

  /// <summary>Gets the selected configuration element, or the project root for shared settings.</summary>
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

  /// <summary>Marks the properties tab as modified after a user edit.</summary>
  public void MarkChanged() => changed();
}
