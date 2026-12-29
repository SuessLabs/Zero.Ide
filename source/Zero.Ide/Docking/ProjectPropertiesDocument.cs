// Copyright Xeno Innovations, Inc. 2026
// See the LICENSE file in the project root for more information.

using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.IO;
using System.Xml.Linq;
using Avalonia.Controls;
using Dock.Model.Mvvm.Controls;
using Zero.Ide.Extensibility.Build;
using Zero.Ide.Extensibility.Dialogs;
using Zero.Ide.ProjectProperties.Pages;
using Zero.Ide.Services.Workspace;
using Zero.Ide.ViewModels.ProjectProperties;

namespace Zero.Ide.Docking;

/// <summary>Represents a category or a lazily rendered page in the properties tree.</summary>
/// <param name="title">The label displayed in the tree.</param>
/// <param name="page">The page provider, or null for a category.</param>
internal sealed class PropertyNode(string title, IProjectPropertiesPageProvider? page = null)
{
  private UserControl? _view;
  public List<PropertyNode> Children { get; } = [];
  public string Title { get; } = title;
  internal IProjectPropertiesPageProvider? Page { get; } = page;
  internal UserControl? View => _view ??= Page?.CreatePage();
}

/// <summary>Hosts shared and configuration-specific settings in a dockable project tab.</summary>
internal sealed class ProjectPropertiesDocument : Document
{
  private readonly List<PropertyNode> _common = [];
  private readonly ProjectWorkspaceLoader _loader;
  private readonly Dictionary<string, List<PropertyNode>> _specific = new(StringComparer.Ordinal);
  private XElement _baseline;
  private string _configuration = "";
  private string _error = "";
  private PropertyNode? _selected;

  /// <summary>Loads the project and initializes its settings pages and configuration commands.</summary>
  /// <param name="loader">The workspace loader that resolves add-ins and saves the project.</param>
  /// <param name="path">The path to the project manifest.</param>
  /// <param name="configuration">The configuration to edit initially, falling back to Debug if unavailable.</param>
  internal ProjectPropertiesDocument(ProjectWorkspaceLoader loader, string path, string configuration)
  {
    _loader = loader;

    ProjectPath = path;
    Title = Path.GetFileName(path) + " • Properties";
    Id = "Properties:" + path;
    CanFloat = true;
    CanClose = true;
    CanPin = false;

    _baseline = ProjectWorkspaceLoader.ReadProjectRoot(path);

    var project = loader.ReadProject(path, _baseline);

    ConfigurationEditor = new BuildConfigurationsViewModel(this);
    InitializePages(project, configuration);
  }

  /// <summary>Gets the visible categories for the selected configuration.</summary>
  public List<PropertyNode> Categories { get; private set; } = [];

  /// <summary>Gets or sets the configuration shared by the toolbar and the configuration list.</summary>
  public string Configuration
  {
    get => _configuration;
    set
    {
      if (value is null || !_specific.ContainsKey(value) || !SetProperty(ref _configuration, value))
        return;

      RefreshTree();
    }
  }

  /// <summary>Gets the commands and pending name for the configuration editor.</summary>
  public BuildConfigurationsViewModel ConfigurationEditor { get; }

  /// <summary>Gets the available configuration names in display order.</summary>
  public ObservableCollection<string> Configurations { get; } = [];

  /// <summary>Gets the control for the selected page.</summary>
  public UserControl? CurrentView => Current?.View;

  /// <summary>Gets the most recent validation or save error.</summary>
  public string Error { get => _error; private set => SetProperty(ref _error, value); }

  /// <summary>Gets the page heading, qualifying General with its category.</summary>
  public string Heading => Current?.Page is { Title: "General" } page ? $"{page.Category} › General" : Current?.Title ?? "";

  /// <summary>Gets the path to the project manifest.</summary>
  public string ProjectPath { get; }

  /// <summary>Gets the label describing which configurations the page edits.</summary>
  public string Scope => Current?.Page?.IsConfigurationSpecific == true ? Configuration : "All configurations";

  /// <summary>Gets or sets the selected tree item.</summary>
  public PropertyNode? Selected
  {
    get => _selected;
    set
    {
      if (value is null || !SetProperty(ref _selected, value))
        return;

      OnPropertyChanged(nameof(CurrentView));
      OnPropertyChanged(nameof(Heading));
      OnPropertyChanged(nameof(Scope));
    }
  }

  /// <summary>Gets the selected page or the first page of the selected category.</summary>
  private PropertyNode? Current => Selected?.Children.Count > 0 ? Selected.Children[0] : Selected;

  /// <summary>Recreates clean page models from a saved XML editor snapshot.</summary>
  /// <param name="root">The validated project XML, including whitespace and comments.</param>
  /// <param name="project">The project parsed from the saved XML.</param>
  internal void Reload(XElement root, ZeroProject project)
  {
    if (IsModified)
      return;

    var configuration = Configuration;
    _baseline = root;
    _common.Clear();
    _specific.Clear();
    Configurations.Clear();

    _configuration = string.Empty;
    Error = string.Empty;

    InitializePages(project, configuration);
  }

  /// <summary>Removes the selected custom configuration and returns the selection to Debug.</summary>
  internal void RemoveConfiguration()
  {
    var name = Configuration;
    if (BuildConstants.IsSupportedConfiguration(name))
      return;

    Configuration = BuildConstants.DebugConfiguration;
    _specific.Remove(name);
    Configurations.Remove(name);
    IsModified = true;
    Error = "";
  }

  /// <summary>Validates all pages before applying their changes to a project draft and saving it.</summary>
  /// <returns>The updated project, or null if validation fails or settings changed on disk.</returns>
  internal ZeroProject? Save()
  {
    Error = "";
    // Explorer may have added or removed files while this tab was open.
    var current = ProjectWorkspaceLoader.ReadProjectRoot(ProjectPath);
    if (!XNode.DeepEquals(current, _baseline))
    {
      if (!XNode.DeepEquals(WithoutMembership(current), WithoutMembership(_baseline)))
      {
        Error = "Project settings changed on disk. Reopen Project Properties before saving.";
        return null;
      }

      _baseline = current;
    }

    var draft = Draft();
    foreach (var item in new List<XElement>(draft.Elements("Configuration")))
      if (!_specific.ContainsKey((string)item.Attribute("Name")!))
        item.Remove();

    var nodes = new List<PropertyNode>(_common);
    foreach (var group in _specific.Values)
      nodes.AddRange(group);

    foreach (var node in nodes)
    {
      var page = node.Page!;
      page.Context.Project = draft;
      page.Context.Error = null;

      if (!page.ValidateChanges())
      {
        Configuration = page.Context.Configuration ?? Configuration;
        Selected = node;
        Error = page.Context.Error ?? $"Check the settings on {node.Title}.";
        return null;
      }
    }

    foreach (var node in nodes)
      node.Page!.ApplyChanges();

    var project = _loader.SaveProperties(ProjectPath, _baseline, draft);
    _baseline = ProjectWorkspaceLoader.ReadProjectRoot(ProjectPath);
    IsModified = false;
    return project;
  }

  /// <summary>Validates the proposed name and selects the new configuration if accepted.</summary>
  /// <param name="name">The trimmed configuration name.</param>
  /// <returns>True if the configuration was added to the draft.</returns>
  internal bool TryAddConfiguration(string name)
  {
    if (!BuildConstants.IsValidName(name) || new HashSet<string>(Configurations, StringComparer.OrdinalIgnoreCase).Contains(name))
    {
      Error = "Choose a unique name of up to 64 letters, digits, hyphens or underscores, starting with a letter or digit.";
      return false;
    }

    LoadPages(name);
    Configurations.Add(name);
    Configuration = name;
    Error = "";
    IsModified = true;
    return true;
  }

  /// <summary>Adds a configuration declaration only when it is missing from the draft.</summary>
  /// <param name="draft">The project XML root to update.</param>
  /// <param name="name">The configuration name to ensure.</param>
  private static void EnsureConfiguration(XElement draft, string name)
  {
    foreach (var item in draft.Elements("Configuration"))
      if ((string?)item.Attribute("Name") == name)
        return;

    draft.Add(new XElement("Configuration", new XAttribute("Name", name)));
  }

  /// <summary>Copies project settings for comparison while ignoring file and folder membership.</summary>
  /// <param name="root">The project XML root to copy.</param>
  /// <returns>A copy without direct file, folder, or whitespace-only text nodes.</returns>
  private static XElement WithoutMembership(XElement root)
  {
    var copy = new XElement(root);
    foreach (var item in new List<XElement>(ProjectItems.Removals(copy)))
      ProjectItems.RemoveRule(item);

    foreach (var node in new List<XNode>(copy.Nodes()))
      if (node is XElement item && (item.Name == "File" || item.Name == "Folder") ||
          node is XText text && string.IsNullOrWhiteSpace(text.Value))
        node.Remove();

    return copy;
  }

  /// <summary>Copies the last saved project and includes configurations added in the tab.</summary>
  /// <returns>An independent XML root for page initialization or saving.</returns>
  private XElement Draft()
  {
    var draft = new XElement(_baseline);
    foreach (var name in _specific.Keys)
      EnsureConfiguration(draft, name);

    return draft;
  }

  /// <summary>Loads shared and per-configuration pages and restores the selected scope.</summary>
  /// <param name="project">The project containing the available configurations.</param>
  /// <param name="configuration">The preferred configuration, falling back to Debug.</param>
  private void InitializePages(ZeroProject project, string configuration)
  {
    LoadPages(null);

    foreach (var name in project.Configurations.Keys)
    {
      LoadPages(name);
      Configurations.Add(name);
    }

    Configuration = _specific.ContainsKey(configuration) ? configuration : BuildConstants.DebugConfiguration;
    IsModified = false;
  }

  /// <summary>Initializes the visible page providers for the requested scope.</summary>
  /// <param name="name">The configuration name, or null for shared settings.</param>
  private void LoadPages(string? name)
  {
    var pages = new List<IProjectPropertiesPageProvider>();
    if (name is null)
      pages.AddRange([
        new PackageMetadataPage(), new DependenciesPage(), new CodeFormattingPage(),
        new StandardHeaderPage(), new BuildConfigurationsPage(ConfigurationEditor)
      ]);
    else
    {
      var binding = _loader.Bindings.Project(Path.GetExtension(ProjectPath));
      pages.Add(new RunSettingsPage(binding?.RunsInstaller == true));
    }

    pages.AddRange(_loader.Addins.GetProjectPropertiesPages());
    var nodes = name is null ? _common : [];
    var draft = Draft();

    if (name != null && !_specific.ContainsKey(name))
    {
      EnsureConfiguration(draft, name);
      _specific.Add(name, nodes);
    }

    foreach (var page in pages)
    {
      if (page.IsConfigurationSpecific != (name != null))
        continue;

      page.Context = new ProjectPropertiesContext(ProjectPath, draft, name, () => IsModified = true);
      if (!page.IsVisibile())
        continue;

      page.Initialize();
      nodes.Add(new PropertyNode(page.Title, page));
    }
  }

  /// <summary>Rebuilds the category tree for the current configuration and restores the selected page when possible.</summary>
  private void RefreshTree()
  {
    var previous = Current?.Page;
    var categories = new List<PropertyNode>();
    var lookup = new Dictionary<string, PropertyNode>();

    // TODO: Make categories as constants
    foreach (var name in new[] { "Application", "Build", "Packages", "Source Code", "Debug" })
      lookup.Add(name, new PropertyNode(name));

    PropertyNode? selection = null;
    foreach (var node in _common)
      Insert(node);

    foreach (var node in _specific[Configuration])
      Insert(node);

    // Group each page by category and restore the previous selection when possible.
    void Insert(PropertyNode node)
    {
      var page = node.Page!;
      if (!lookup.TryGetValue(page.Category, out var category))
        lookup.Add(page.Category, category = new PropertyNode(page.Category));

      if (page.Title == "General")
        category.Children.Insert(0, node);
      else
        category.Children.Add(node);

      if (page.Category == previous?.Category && page.Title == previous.Title)
        selection = node;
    }

    foreach (var category in lookup.Values)
      if (category.Children.Count > 0)
        categories.Add(category);

    Categories = categories;
    OnPropertyChanged(nameof(Categories));

    Selected = selection ?? categories[0].Children[0];
    OnPropertyChanged(nameof(Scope));
  }
}
