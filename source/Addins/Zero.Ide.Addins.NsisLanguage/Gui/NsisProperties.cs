// Copyright Xeno Innovations, Inc. 2026
// See the LICENSE file in the project root for more information.

using System;
using System.IO;
using Zero.Ide.Extensibility.Dialogs;
using Zero.Ide.Extensibility.Formatting;
using Zero.Ide.Extensibility.Projects;

namespace Zero.Ide.Addins.NsisLanguage.Gui;

public sealed class NsisApplicationPage : StartupPropertiesPage
{
  protected override IProjectBinding Binding { get; } = new NsisProjectBinding();

  public override void Initialize()
  {
    base.Initialize();
    Note("NSIS • Windows installer\nSet the installer name and output path with OutFile in the startup script.");
  }

  public override bool IsVisibile() => Path.GetExtension(Context.ProjectPath).Equals(Binding.ProjectExtension, StringComparison.OrdinalIgnoreCase);
}

public sealed class NsisCompilerPage : ProjectFormPage
{
  public override string Category => "Build";
  public override bool IsConfigurationSpecific => true;
  public override string Title => "Compiler";

  public override void ApplyChanges() => WriteFields(Context.Settings);

  public override void Initialize()
  {
    Field("Defines", "Preprocessor definitions (one per line)", (string?)Context.Settings.Attribute("Defines"), true, "NAME or NAME=value");
    Switch("WarningsAsErrors", "Treat warnings as errors", (bool?)Context.Settings.Attribute("WarningsAsErrors") ?? false);
  }

  public override bool IsVisibile() => Path.GetExtension(Context.ProjectPath).Equals(".nsisproj", StringComparison.OrdinalIgnoreCase);

  public override bool ValidateChanges()
  {
    foreach (var line in Value("Defines").Split(['\r', '\n'], StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
    {
      var key = line.Split('=', 2)[0];
      if (key.Length == 0 || key.Contains(' ') || key.Contains('\t'))
        return Invalid("Enter a definition name without whitespace.");
    }

    return true;
  }
}

public sealed class NsisCodeFormatter : WhitespaceFormatter
{
  public override bool Supports(string extension) => extension.ToLowerInvariant() is ".nsi" or ".nsh" or ".nsl";
}
