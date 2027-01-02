// Copyright Xeno Innovations, Inc. 2026
// See the LICENSE file in the project root for more information.

using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using Prism.Commands;
using Prism.Dialogs;
using Zero.Ide.Addins;
using Zero.Ide.Models;
using Zero.Ide.Templates;

namespace Zero.Ide.ViewModels.Dialogs;

/// <summary>Coordinates template selection, live preview and creation in the modal project wizard.</summary>
public sealed class NewProjectDialogViewModel : ViewModelBase, IDialogAware
{
  internal const string SolutionPathKey = "SolutionPath";
  private const string AllCategories = "All templates";
  private readonly IReadOnlyList<ProjectTemplate> _templates;
  private string? _category;
  private ProjectTemplate? _selected;
  private string _projectName = "";
  private string _solutionName = "";
  private string _location = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "Projects");
  private bool _nested = true;
  private bool _git;
  private bool _ignore = true;
  private bool _configuring;
  private bool _busy;
  private string _error = "";
  private ProjectPlan? _plan;

  /// <summary>Loads current add-in contributions when the wizard opens.</summary>
  /// <param name="host">The IDE's initialized Lite.Addins registry.</param>
  public NewProjectDialogViewModel(AddinHost host)
  {
    _templates = host.GetProjectTemplates();
    var categories = new List<string>();
    foreach (var template in _templates)
      if (!categories.Contains(template.Category))
        categories.Add(template.Category);

    categories.Sort(StringComparer.CurrentCultureIgnoreCase);
    if (categories.Count > 0)
      categories.Insert(0, AllCategories);
    Categories = categories;
    CmdPrevious = new DelegateCommand(() => Configure(false), () => IsConfiguring && !IsBusy);
    CmdNext = new AsyncDelegateCommand(NextAsync, () => !IsBusy && SelectedTemplate != null &&
      (!IsConfiguring || (_plan != null && ProjectName.Length > 0 && SolutionName.Length > 0)));
    CmdCancel = new DelegateCommand(() => RequestClose.Invoke(ButtonResult.Cancel), CanCloseDialog);
    Category = Categories.Count == 0 ? null : Categories[0];
    if (Categories.Count == 0)
      Error = "No project templates are available. Enable a project template add-in.";
  }

  /// <summary>Gets the listener used to close the dialog with a result.</summary>
  public DialogCloseListener RequestClose { get; }

  /// <summary>Gets the command that returns to template selection.</summary>
  public DelegateCommand CmdPrevious { get; }

  /// <summary>Gets the command that advances the wizard or creates the project.</summary>
  public AsyncDelegateCommand CmdNext { get; }

  /// <summary>Gets the command that cancels project creation.</summary>
  public DelegateCommand CmdCancel { get; }

  /// <summary>Gets the available project template categories.</summary>
  public IReadOnlyList<string> Categories { get; }

  /// <summary>Gets the project templates in the selected category.</summary>
  public IReadOnlyList<ProjectTemplate> Templates { get; private set; } = [];

  /// <summary>Gets the heading for the current wizard step.</summary>
  public string Heading => IsConfiguring ? $"Configure your new {SelectedTemplate?.Name}" : "Choose a template for your new project";

  /// <summary>Gets whether the wizard is showing project settings.</summary>
  public bool IsConfiguring => _configuring;

  /// <summary>Gets whether project creation is underway.</summary>
  public bool IsBusy => _busy;

  /// <summary>Gets the current validation or creation error.</summary>
  public string Error { get => _error; private set => SetProperty(ref _error, value); }

  /// <summary>Gets the proposed solution and project tree.</summary>
  public IReadOnlyList<WorkspaceNode> Preview { get; private set; } = [];

  /// <summary>Gets the parent category in the project properties tree.</summary>
  public string? Category
  {
    get => _category;
    set
    {
      if (SetProperty(ref _category, value))
      {
        var matches = new List<ProjectTemplate>();
        foreach (var template in _templates)
          if (value == AllCategories || template.Category == value)
            matches.Add(template);

        matches.Sort((left, right) => StringComparer.CurrentCultureIgnoreCase.Compare(left.Name, right.Name));
        Templates = matches;
        RaisePropertyChanged(nameof(Templates));
        SelectedTemplate = matches.Count == 0 ? null : matches[0];
      }
    }
  }

  /// <summary>Gets or sets the project template to instantiate.</summary>
  public ProjectTemplate? SelectedTemplate
  {
    get => _selected;
    set
    {
      if (SetProperty(ref _selected, value))
        Refresh();
    }
  }

  /// <summary>Gets or sets the proposed project name.</summary>
  public string ProjectName
  {
    get => _projectName;
    set
    {
      var follow = _solutionName == _projectName;
      if (SetProperty(ref _projectName, value ?? ""))
      {
        if (follow)
          SetProperty(ref _solutionName, _projectName, nameof(SolutionName));
        Refresh();
      }
    }
  }

  /// <summary>Gets or sets the proposed solution name.</summary>
  public string SolutionName { get => _solutionName; set => SetProperty(ref _solutionName, value ?? "", Refresh); }

  /// <summary>Gets or sets the destination directory.</summary>
  public string Location { get => _location; set => SetProperty(ref _location, value ?? "", Refresh); }

  /// <summary>Gets or sets whether the project uses a nested directory.</summary>
  public bool Nested { get => _nested; set => SetProperty(ref _nested, value, Refresh); }

  /// <summary>Gets or sets whether to initialize a Git repository.</summary>
  public bool UseGit { get => _git; set => SetProperty(ref _git, value, Refresh); }

  /// <summary>Gets or sets whether to create a Git ignore file.</summary>
  public bool AddIgnore { get => _ignore; set => SetProperty(ref _ignore, value, Refresh); }

  /// <summary>Prevents closing while project creation is in progress.</summary>
  /// <returns>True when project creation is idle.</returns>
  public bool CanCloseDialog() => !IsBusy;

  /// <summary>Handles dismissal after the project dialog has returned its result.</summary>
  public void OnDialogClosed() { }

  /// <summary>Opens the wizard with its existing template selection and defaults.</summary>
  /// <param name="parameters">The parameters supplied by Prism when opening the dialog.</param>
  public void OnDialogOpened(IDialogParameters parameters) { }

  /// <summary>Changes steps while retaining the user's settings.</summary>
  /// <param name="configure">Whether to show the configuration form.</param>
  private void Configure(bool configure)
  {
    SetProperty(ref _configuring, configure, nameof(IsConfiguring));
    RaisePropertyChanged(nameof(Heading));
    Refresh();
  }

  /// <summary>Previews the same output plan that the second Next click writes to disk.</summary>
  private void Refresh()
  {
    Error = "";
    _plan = null;
    Preview = [];
    if (IsConfiguring && SelectedTemplate is { } template)
    {
      try
      {
        var project = ProjectName.Length == 0 ? "Project" : ProjectName;
        var solution = SolutionName.Length == 0 ? "Solution" : SolutionName;
        _plan = ProjectPlan.Prepare(template, Location, solution, project, Nested, UseGit, AddIgnore);
        Preview = [BuildPreview(_plan, solution)];
      }
      catch (Exception ex) when (ex is IOException or InvalidDataException or ArgumentException or NotSupportedException)
      {
        Error = ex.Message;
      }
    }

    RaisePropertyChanged(nameof(Preview));
    CmdNext.RaiseCanExecuteChanged();
    CmdPrevious.RaiseCanExecuteChanged();
    CmdCancel.RaiseCanExecuteChanged();
  }

  /// <summary>Groups planned files by directory without scanning the file system.</summary>
  /// <param name="plan">The validated, solution-relative file list.</param>
  /// <param name="solution">The name of the new solution folder.</param>
  /// <returns>The root of the proposed workspace tree.</returns>
  private static WorkspaceNode BuildPreview(ProjectPlan plan, string solution)
  {
    var root = WorkspaceNode.CreateGroup(plan.DirectoryPath, solution, [new WorkspaceNode(plan.SolutionFile, false)]);
    var folders = new Dictionary<string, WorkspaceNode>();
    foreach (var path in plan.Files.Keys)
    {
      if (path == plan.SolutionFile)
        continue;

      var parent = root;
      var prefix = "";
      var parts = path.Split('/');
      for (int i = 0; i < parts.Length - 1; i++)
      {
        prefix += parts[i] + "/";
        if (!folders.TryGetValue(prefix, out var child))
        {
          child = WorkspaceNode.CreateGroup(prefix, parts[i], []);
          folders.Add(prefix, child);
          parent.Children.Add(child);
        }

        parent = child;
      }

      parent.Children.Add(new WorkspaceNode(path, false));
    }

    var location = Path.GetDirectoryName(plan.DirectoryPath)!;
    return WorkspaceNode.CreateGroup(location, location, [root]);
  }

  /// <summary>Advances to configuration or publishes the solution, keeping failures editable.</summary>
  /// <returns>A task that completes when the wizard finishes the current step.</returns>
  private async Task NextAsync()
  {
    if (!IsConfiguring)
    {
      Configure(true);
      return;
    }

    if (_plan is not { } plan || IsBusy)
      return;

    SetProperty(ref _busy, true, nameof(IsBusy));
    CmdCancel.RaiseCanExecuteChanged();
    CmdPrevious.RaiseCanExecuteChanged();
    string path;
    try
    {
      path = await Task.Run(plan.Create);
    }
    catch (Exception ex)
    {
      Error = ex.Message;
      return;
    }
    finally
    {
      SetProperty(ref _busy, false, nameof(IsBusy));
      CmdCancel.RaiseCanExecuteChanged();
      CmdPrevious.RaiseCanExecuteChanged();
    }

    RequestClose.Invoke(new DialogParameters { { SolutionPathKey, path } }, ButtonResult.OK);
  }
}
