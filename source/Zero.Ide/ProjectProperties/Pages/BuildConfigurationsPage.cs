// Copyright Xeno Innovations, Inc. 2026
// See the LICENSE file in the project root for more information.

using Avalonia.Controls;
using Avalonia.Data;
using Zero.Ide.Docking;
using Zero.Ide.Extensibility.Dialogs;

namespace Zero.Ide.ProjectProperties.Pages;

/// <summary>Provides the Build page for adding, selecting and removing named configurations.</summary>
/// <param name="document">The document that owns the draft configuration list and edit commands.</param>
internal sealed class BuildConfigurationsPage(ProjectPropertiesDocument document) : ProjectPropertiesPage
{
  /// <summary>Gets the parent category in the project properties tree.</summary>
  public override string Category => "Build";

  /// <summary>Gets the page title displayed under its category.</summary>
  public override string Title => "Configurations";

  /// <summary>Leaves configuration edits in the document draft managed by the bound commands.</summary>
  public override void ApplyChanges()
  { }

  /// <summary>Creates the configuration list, name field and add and remove buttons.</summary>
  /// <returns>A control bound to the project document and its configuration commands.</returns>
  public override UserControl CreatePage()
  {
    var name = new TextBox { Watermark = "New configuration name" };
    name.Bind(TextBox.TextProperty, new Binding(nameof(document.NewName)) { Mode = BindingMode.TwoWay });

    var list = new ListBox { ItemsSource = document.Configurations, MaxHeight = 220 };
    list.Bind(ListBox.SelectedItemProperty, new Binding(nameof(document.Configuration)) { Mode = BindingMode.TwoWay });

    return new UserControl
    {
      DataContext = document,
      Content = new StackPanel
      {
        Spacing = 12,
        Children =
        {
          list,
          new Button { Content = "Remove selected", Command = document.RemoveConfiguration },
          name,
          new Button { Content = "Add configuration", Command = document.AddConfiguration },
        },
      },
    };
  }
}
