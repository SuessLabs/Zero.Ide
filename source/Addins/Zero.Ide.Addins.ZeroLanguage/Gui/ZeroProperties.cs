// Copyright Xeno Innovations, Inc. 2026
// See the LICENSE file in the project root for more information.

using System;
using System.Collections.Generic;
using System.IO;
using System.Xml.Linq;
using Zero.Ide.Extensibility.Build;
using Zero.Ide.Extensibility.Dialogs;
using Zero.Ide.Extensibility.Formatting;
using Zero.Ide.Extensibility.Projects;

namespace Zero.Ide.Addins.ZeroLanguage.Gui;

public sealed class ZeroApplicationPage : StartupPropertiesPage
{
  protected override IProjectBinding Binding { get; } = new ZeroProjectBinding();

  public override void Initialize()
  {
    base.Initialize();
    Note("Zero Assembly • Executable\nThe #TARGET directive in the source selects the operating system and architecture.");
  }

  public override bool IsVisibile() => Path.GetExtension(Context.ProjectPath).Equals(Binding.ProjectExtension, StringComparison.OrdinalIgnoreCase);
}

public sealed class ZeroCompilerPage : ZeroPropertiesPage
{
  public override string Title => "Compiler";

  public override void ApplyChanges()
  {
    var root = Context.Project;
    var point = Value("Point").Trim();

    root.Element("Entry")!.SetAttributeValue("Point", point.Length == 0 ? null : point);
    var existing = new List<XElement>(root.Elements("IncludeDirectory"));
    var index = 0;

    foreach (var path in Includes())
    {
      if (index < existing.Count)
        existing[index].SetAttributeValue("Path", path);
      else
        root.Add(new XElement("IncludeDirectory", new XAttribute("Path", path)));

      index++;
    }

    for (; index < existing.Count; index++)
      existing[index].Remove();
  }

  public override void Initialize()
  {
    var entry = new ZeroProjectBinding().ReadEntry(Context.Project);
    Field("Point", "Entry label", entry.Point, hint: "Compiler default");
    Field("Includes", "Include directories (one relative path per line)", string.Join("\n", entry.IncludeDirectories ?? []), true);
  }

  public override bool ValidateChanges()
  {
    var point = Value("Point").Trim();
    for (var i = 0; i < point.Length; i++)
      if (!(char.IsLetter(point[i]) || point[i] is '_' or '.' || (i > 0 && char.IsDigit(point[i]))))
        return Invalid("Enter a valid assembly label.");

    foreach (var path in Includes())
      if (Path.IsPathRooted(path) || path.Contains(':'))
        return Invalid("Include directories must be relative to the project.");

    return true;
  }

  private string[] Includes() => Value("Includes").Split(['\r', '\n'], StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
}

public sealed class ZeroDebugPage : ZeroPropertiesPage
{
  public override string Category => "Debug";
  public override bool IsConfigurationSpecific => true;
  public override string Title => "Symbols";

  public override void ApplyChanges() => WriteFields(Context.Settings);

  public override void Initialize()
  {
    Switch("DebugSymbols", "Generate a debug map", (bool?)Context.Settings.Attribute("DebugSymbols") ?? Context.Configuration == "Debug");
    Note("Start Debugging always generates a debug map. The debugger supports Windows x86 targets.");
  }
}

public sealed class ZeroOutputPage : ZeroPropertiesPage
{
  public override bool IsConfigurationSpecific => true;
  public override string Title => "Output";

  public override void ApplyChanges() => WriteFields(Context.Settings);

  public override void Initialize()
  {
    Field("OutputName", "Executable name", (string?)Context.Settings.Attribute("OutputName"), hint: "Startup file name without extension");
    Field("OutputFolder", "Output subfolder", (string?)Context.Settings.Attribute("OutputFolder"), hint: "Optional folder name");
    Note($"Output base: {ZeroCompilerProvider.OutputDirectoryName}/{Context.Configuration}/<startup file>/ beside the startup source.");
  }

  public override bool ValidateChanges()
  {
    foreach (var key in new[] { "OutputName", "OutputFolder" })
      if (Value(key).Length > 0 && !BuildConstants.IsValidName(Value(key)))
        return Invalid("Use a name starting with a letter or digit, followed by letters, digits, underscores or hyphens (up to 64 characters).");

    return true;
  }
}

public abstract class ZeroPropertiesPage : ProjectFormPage
{
  public override string Category => "Build";

  public override bool IsVisibile() => Path.GetExtension(Context.ProjectPath).Equals(".zproj", StringComparison.OrdinalIgnoreCase);
}

public sealed class ZeroCodeFormatter : WhitespaceFormatter
{
  public override bool Supports(string extension) => extension.ToLowerInvariant() is ".zasm" or ".zh" or ".zsrc";
}
