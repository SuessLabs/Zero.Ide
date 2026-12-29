// Copyright Xeno Innovations, Inc. 2026
// See the LICENSE file in the project root for more information.

using System;
using System.IO;
using Zero.Ide.Extensibility.Dialogs;
using Zero.Ide.Services;

namespace Zero.Ide.ProjectProperties.Pages;

/// <summary>Edits launch settings for the selected build configuration.</summary>
internal sealed class RunSettingsPage : ProjectFormPage
{
  /// <summary>Gets the parent category in the project properties tree.</summary>
  public override string Category => "Build";

  /// <summary>Gets whether each configuration has its own launch settings.</summary>
  public override bool IsConfigurationSpecific => true;

  /// <summary>Gets the page title displayed under its category.</summary>
  public override string Title => "General";

  /// <summary>Gets whether the current project builds an NSIS installer.</summary>
  private bool Installer => Path.GetExtension(Context.ProjectPath).Equals(".nsisproj", StringComparison.OrdinalIgnoreCase);

  /// <summary>Writes launch attributes to the selected configuration in the draft.</summary>
  public override void ApplyChanges() => WriteFields(Context.Settings);

  /// <summary>Loads arguments and working directory, plus environment variables for non-installer projects.</summary>
  public override void Initialize()
  {
    Note("Run without debugging");
    Field("Arguments", "Command-line arguments", (string?)Context.Settings.Attribute("Arguments"));
    Field("WorkingDirectory", "Run in directory", (string?)Context.Settings.Attribute("WorkingDirectory"),
      hint: Installer ? "Installer directory" : "Startup source directory");

    if (!Installer)
      Field("Environment", "Environment variables (one NAME=value per line)", (string?)Context.Settings.Attribute("Environment"), true);
  }

  /// <summary>Checks the environment variable syntax for projects that expose it.</summary>
  /// <returns>True for installers or valid environment entries, otherwise false.</returns>
  public override bool ValidateChanges()
  {
    try
    {
      if (!Installer)
        ProjectConfigurations.ParseEnvironment(Value("Environment"));

      return true;
    }
    catch (InvalidDataException ex)
    {
      return Invalid(ex.Message);
    }
  }
}
