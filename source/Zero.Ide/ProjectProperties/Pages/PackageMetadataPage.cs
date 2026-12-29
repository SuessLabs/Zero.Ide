// Copyright Xeno Innovations, Inc. 2026
// See the LICENSE file in the project root for more information.

using System.Xml.Linq;
using Zero.Ide.Extensibility.Dialogs;

namespace Zero.Ide.ProjectProperties.Pages;

/// <summary>Edits distribution metadata shared by all build configurations.</summary>
internal sealed class PackageMetadataPage : ProjectFormPage
{
  /// <summary>Gets the parent category in the project properties tree.</summary>
  public override string Category => "Application";

  /// <summary>Gets the page title displayed under its category.</summary>
  public override string Title => "Package";

  /// <summary>Writes edited attributes to the draft Package element.</summary>
  public override void ApplyChanges()
  {
    var package = Context.Project.Element("Package") ?? new XElement("Package");
    WriteFields(package);
    if (package.Parent == null && package.HasAttributes)
      Context.Project.Add(package);
  }

  /// <summary>Creates fields for package identity, authorship and distribution links.</summary>
  public override void Initialize()
  {
    Note("Project metadata for distribution. Installer resources and compiler directives remain in the source.");
    var package = Context.Project.Element("Package");

    foreach (var key in new[] { "Title", "Version", "Authors", "Description", "Copyright", "ProjectUrl", "Icon" })
    {
      var label = key switch { "ProjectUrl" => "Project URL", "Version" => "Package version", _ => key };
      Field(key, label, (string?)package?.Attribute(key), key == "Description");
    }
  }
}
