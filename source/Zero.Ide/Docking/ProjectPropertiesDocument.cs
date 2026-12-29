// Copyright Xeno Innovations, Inc. 2026
// See the LICENSE file in the project root for more information.

using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.IO;
using System.Xml.Linq;
using Avalonia.Controls;
using Dock.Model.Mvvm.Controls;
using Prism.Commands;
using Zero.Ide.Extensibility;
using Zero.Ide.Extensibility.Dialogs;
using Zero.Ide.Models;
using Zero.Ide.Services;
using Zero.Ide.ViewModels;

namespace Zero.Ide.Docking;

internal sealed class PropertyNode(string title, IProjectPropertiesPageProvider? page = null)
{
  private UserControl? _view;
  public string Title { get; } = title;
  public List<PropertyNode> Children { get; } = [];
  internal IProjectPropertiesPageProvider? Page { get; } = page;
  internal UserControl? View => _view ??= Page?.CreatePage();
}

internal sealed class ProjectPropertiesDocument : Document
{
  private readonly ProjectWorkspaceLoader _loader;
  private readonly List<PropertyNode> _common = [];
  private readonly Dictionary<string, List<PropertyNode>> _specific = new(StringComparer.Ordinal);
  private XElement _baseline;
  private string _configuration = "";
  private string _newName = "";
  private string _error = "";
  private PropertyNode? _selected;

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
    AddConfiguration = new DelegateCommand(Add);
    RemoveConfiguration = new DelegateCommand(Remove, () => !BuildConstants.IsSupportedConfiguration(Configuration));
    LoadPages(null);
    foreach (var name in project.Configurations.Keys)
    {
      LoadPages(name);
      Configurations.Add(name);
    }

    Configuration = _specific.ContainsKey(configuration) ? configuration : BuildConstants.DebugConfiguration;
    IsModified = false;
  }

  public string ProjectPath { get; }
  public ObservableCollection<string> Configurations { get; } = [];
  public List<PropertyNode> Categories { get; private set; } = [];
  public DelegateCommand AddConfiguration { get; }
  public DelegateCommand RemoveConfiguration { get; }
  public string NewName { get => _newName; set => SetProperty(ref _newName, value); }
  public string Error { get => _error; private set => SetProperty(ref _error, value); }
  public string Configuration
  {
    get => _configuration;
    set
    {
      if (value is null || !_specific.ContainsKey(value) || !SetProperty(ref _configuration, value))
        return;

      RefreshTree();
      RemoveConfiguration.RaiseCanExecuteChanged();
    }
  }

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

  private PropertyNode? Current => Selected?.Children.Count > 0 ? Selected.Children[0] : Selected;
  public UserControl? CurrentView => Current?.View;
  public string Heading => Current?.Title ?? "";
  public string Scope => Current?.Page?.IsConfigurationSpecific == true ? Configuration : "All configurations";

  private void LoadPages(string? name)
  {
    var pages = new List<IProjectPropertiesPageProvider>();
    if (name is null)
      pages.AddRange([new PackagePage(), new PackagesPage(), new FormattingPage(), new HeaderPage(), new ConfigurationsPage(this)]);
    else
      pages.Add(new RunPropertiesPage());

    pages.AddRange(_loader.Addins.GetProjectPropertiesPages());
    var nodes = name is null ? _common : new List<PropertyNode>();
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

  private void RefreshTree()
  {
    var previous = Current?.Page;
    var categories = new List<PropertyNode>();
    var lookup = new Dictionary<string, PropertyNode>();
    foreach (var name in new[] { "Application", "Build", "Packages", "Source Code", "Debug" })
      lookup.Add(name, new PropertyNode(name));

    PropertyNode? selection = null;
    foreach (var node in _common)
      Insert(node);
    foreach (var node in _specific[Configuration])
      Insert(node);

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

  private void Add()
  {
    var name = NewName.Trim();
    if (!BuildConstants.IsValidName(name) || new HashSet<string>(Configurations, StringComparer.OrdinalIgnoreCase).Contains(name))
    {
      Error = "Choose a unique name of up to 64 letters, digits, hyphens or underscores, starting with a letter or digit.";
      return;
    }

    LoadPages(name);
    Configurations.Add(name);
    Configuration = name;
    NewName = "";
    Error = "";
    IsModified = true;
  }

  private void Remove()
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

  private static void EnsureConfiguration(XElement draft, string name)
  {
    foreach (var item in draft.Elements("Configuration"))
      if ((string?)item.Attribute("Name") == name)
        return;

    draft.Add(new XElement("Configuration", new XAttribute("Name", name)));
  }

  private XElement Draft()
  {
    var draft = new XElement(_baseline);
    foreach (var name in _specific.Keys)
      EnsureConfiguration(draft, name);

    return draft;
  }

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

  private static XElement WithoutMembership(XElement root)
  {
    var copy = new XElement(root);
    foreach (var node in new List<XNode>(copy.Nodes()))
      if (node is XElement item && (item.Name == "File" || item.Name == "Folder") ||
          node is XText text && string.IsNullOrWhiteSpace(text.Value))
        node.Remove();

    return copy;
  }
}
