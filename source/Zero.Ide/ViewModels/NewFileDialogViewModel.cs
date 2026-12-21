// Copyright Xeno Innovations, Inc. 2026
// See the LICENSE file in the project root for more information.

using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using Prism.Commands;
using Prism.Dialogs;
using Zero.Ide.Addins;
using Zero.Ide.Services;
using Zero.Ide.Templates;

namespace Zero.Ide.ViewModels;

/// <summary>Chooses an add-in file template and creates a draft or a project member.</summary>
public sealed class NewFileDialogViewModel : ViewModelBase, IDialogAware
{
  internal const string ProjectKey = "projectPath";
  internal const string SolutionKey = "solutionPath";
  internal const string ResultKey = "newFile";
  private const string All = "All templates";
  private readonly IReadOnlyList<FileTemplate> _files;
  private readonly ProjectWorkspaceLoader _workspaces;
  private string? _category;
  private FileTemplate? _selected;
  private string _project = "";
  private string _solution = "";
  private string _name = "";
  private string _error = "";
  private bool _addToProject;
  private bool _busy;

  /// <summary>Discovers the installed templates when the modal picker opens.</summary>
  /// <param name="host">Active IDE add-in registry.</param>
  public NewFileDialogViewModel(AddinHost host)
  {
    _workspaces = host.Workspaces;
    _files = host.GetFileTemplates();
    var categories = new List<string>();
    foreach (var file in _files)
      if (!categories.Contains(file.Category))
        categories.Add(file.Category);

    categories.Sort(StringComparer.CurrentCultureIgnoreCase);
    categories.Insert(0, All);
    Categories = categories;
    CmdCancel = new DelegateCommand(() => RequestClose.Invoke(ButtonResult.Cancel), CanCloseDialog);
    CmdCreate = new AsyncDelegateCommand(CreateAsync, () => !IsBusy && SelectedTemplate != null && Error.Length == 0 && FileName.Length > 0);
    Category = All;
  }

  public DialogCloseListener RequestClose { get; }
  public DelegateCommand CmdCancel { get; }
  public AsyncDelegateCommand CmdCreate { get; }
  public IReadOnlyList<string> Categories { get; }
  public IReadOnlyList<FileTemplate> Templates { get; private set; } = [];
  public bool IsBusy => _busy;
  public bool HasProject => _project.Length > 0;
  public string ProjectLabel => $"Add to {Path.GetFileName(_project)}";
  public string Error { get => _error; private set => SetProperty(ref _error, value); }
  public string FileName { get; private set; } = "";
  public string Destination => AddToProject ? Path.Combine(Path.GetDirectoryName(_project)!, FileName) : $"Unsaved tab · {FileName}";

  public bool AddToProject
  {
    get => _addToProject;
    set => SetProperty(ref _addToProject, value && HasProject, Refresh);
  }

  public string Name
  {
    get => _name;
    set => SetProperty(ref _name, value ?? "", Refresh);
  }

  public string? Category
  {
    get => _category;
    set
    {
      if (!SetProperty(ref _category, value))
        return;

      var choices = new List<FileTemplate>();
      foreach (var file in _files)
        if (value == All || file.Category == value)
          choices.Add(file);

      Templates = choices;
      RaisePropertyChanged(nameof(Templates));
      SelectedTemplate = choices.Count > 0 ? choices[0] : null;
    }
  }

  public FileTemplate? SelectedTemplate
  {
    get => _selected;
    set => SetProperty(ref _selected, value, Refresh);
  }

  /// <inheritdoc />
  public void OnDialogOpened(IDialogParameters parameters)
  {
    _project = parameters.GetValue<string>(ProjectKey) ?? "";
    _solution = parameters.GetValue<string>(SolutionKey) ?? "";
    RaisePropertyChanged(nameof(HasProject));
    RaisePropertyChanged(nameof(ProjectLabel));
    AddToProject = HasProject;
    Name = parameters.GetValue<string>(EditorDialogService.FileNameKey) ?? "Untitled";
  }

  /// <inheritdoc />
  public bool CanCloseDialog() => !IsBusy;

  /// <inheritdoc />
  public void OnDialogClosed() { }

  /// <summary>Validates the filename and previews the destination without touching the disk.</summary>
  private void Refresh()
  {
    FileName = "";
    Error = "";
    try
    {
      if (SelectedTemplate is not { } file)
        Error = "No file templates are available.";
      else if (Name.Length > 0)
      {
        TemplatePath.Validate(Name, singleName: true);
        var name = Name.EndsWith(file.Extension, StringComparison.OrdinalIgnoreCase) ? Name : Name + file.Extension;
        FileName = TemplatePath.Validate(name, singleName: true);
        if (_workspaces.IsManifest(name))
          Error = "Use New Project for workspace files.";
      }
    }
    catch (InvalidDataException ex)
    {
      Error = ex.Message;
    }

    RaisePropertyChanged(nameof(FileName));
    RaisePropertyChanged(nameof(Destination));
    CmdCreate.RaiseCanExecuteChanged();
  }

  /// <summary>Expands the selected content and keeps the dialog open if the project cannot be updated.</summary>
  private async Task CreateAsync()
  {
    if (SelectedTemplate is not { } file || IsBusy || FileName.Length == 0 || Error.Length > 0)
      return;

    var name = FileName;
    var stem = Path.GetFileNameWithoutExtension(name);
    var project = AddToProject ? Path.GetFileNameWithoutExtension(_project) : stem;
    var solution = AddToProject && _solution.Length > 0 ? Path.GetFileNameWithoutExtension(_solution) : project;
    var text = file.ExpandContent(name, project, solution);

    string? path = null;
    if (AddToProject)
    {
      SetProperty(ref _busy, true, nameof(IsBusy));
      CmdCancel.RaiseCanExecuteChanged();
      try
      {
        path = await Task.Run(() => _workspaces.AddProjectFile(_project, name, text));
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
      }
    }

    RequestClose.Invoke(new DialogParameters { { ResultKey, new NewFileResult(name, text, path) } }, ButtonResult.OK);
  }
}
