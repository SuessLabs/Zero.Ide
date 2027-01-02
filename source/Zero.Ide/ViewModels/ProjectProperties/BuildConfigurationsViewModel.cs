// Copyright Xeno Innovations, Inc. 2026
// See the LICENSE file in the project root for more information.

using Prism.Commands;
using Zero.Ide.Docking;
using Zero.Ide.Extensibility.Build;

namespace Zero.Ide.ViewModels.ProjectProperties;

/// <summary>Manages the pending configuration name and commands for a project draft.</summary>
internal sealed class BuildConfigurationsViewModel : ViewModelBase
{
  private string _newName = "";

  /// <summary>Connects configuration actions to the active project draft.</summary>
  /// <param name="document">The project tab that owns the configuration list and selection.</param>
  internal BuildConfigurationsViewModel(ProjectPropertiesDocument document)
  {
    Document = document;
    AddConfiguration = new DelegateCommand(Add);
    RemoveConfiguration = new DelegateCommand(document.RemoveConfiguration,
      () => !BuildConstants.IsSupportedConfiguration(Document.Configuration))
      .ObservesProperty(() => Document.Configuration);
  }

  /// <summary>Gets the project draft shared with the configuration selector.</summary>
  public ProjectPropertiesDocument Document { get; }

  /// <summary>Gets or sets the proposed name before it is validated.</summary>
  public string NewName { get => _newName; set => SetProperty(ref _newName, value); }

  /// <summary>Gets the command that adds a named configuration.</summary>
  public DelegateCommand AddConfiguration { get; }

  /// <summary>Gets the command that removes a custom configuration.</summary>
  public DelegateCommand RemoveConfiguration { get; }

  /// <summary>Adds a configuration and retains rejected names for correction.</summary>
  private void Add()
  {
    if (Document.TryAddConfiguration(NewName.Trim()))
      NewName = "";
  }
}
