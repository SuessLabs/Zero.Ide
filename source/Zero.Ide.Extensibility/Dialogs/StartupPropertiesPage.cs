// Copyright Xeno Innovations, Inc. 2026
// See the LICENSE file in the project root for more information.

using System;
using System.IO;
using System.Xml.Linq;
using Zero.Ide.Extensibility.Projects;

namespace Zero.Ide.Extensibility.Dialogs;

/// <summary>Edits the primary source while retaining the previous source as a project member.</summary>
public abstract class StartupPropertiesPage : ProjectFormPage
{
  /// <summary>Gets the Application category for the startup settings.</summary>
  public override string Category => "Application";
  /// <summary>Gets the General page label.</summary>
  public override string Title => "General";
  /// <summary>Gets the binding used to read and validate the startup file.</summary>
  protected abstract IProjectBinding Binding { get; }

  /// <summary>Updates the startup declaration and retains the former source as a project member.</summary>
  public override void ApplyChanges()
  {
    var root = Context.Project;
    var old = Binding.ReadEntry(root).Path;
    var path = Value("Path").Trim();

    if (old == path)
      return;

    var entry = root.Element(Binding.EntryElement)!;
    if (entry.Attribute("Path") is { } attribute)
      attribute.Value = path;
    else
      entry.Value = path;

    var directory = Path.GetDirectoryName(Context.ProjectPath)!;
    var original = Path.GetFullPath(old.Replace('\\', '/'), directory);
    var comparison = OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
    foreach (var item in root.Elements("File"))
      if (string.Equals(Path.GetFullPath(((string)item.Attribute("Path")!).Replace('\\', '/'), directory), original, comparison))
        return;

    root.Add(new XElement("File", new XAttribute("Path", old)));
  }

  /// <summary>Loads the startup path from the project's entry declaration.</summary>
  public override void Initialize()
  {
    Field("Path", "Startup file", Binding.ReadEntry(Context.Project).Path, hint: "Project-relative path");
  }

  /// <summary>Checks the proposed startup file against the binding's supported inputs.</summary>
  /// <returns>True for an accepted project-relative startup path, otherwise false.</returns>
  public override bool ValidateChanges()
  {
    var path = Value("Path").Trim();
    if (path.Length == 0 || Path.IsPathRooted(path) || path.Contains(':'))
      return Invalid("Enter a project-relative startup file.");

    foreach (var file in Binding.FileTypes)
      if (file.Buildable && Path.GetExtension(path).Equals(file.Extension, StringComparison.OrdinalIgnoreCase))
        return true;

    return path == Binding.ReadEntry(Context.Project).Path || Invalid("Choose a buildable startup file for this project.");
  }
}
