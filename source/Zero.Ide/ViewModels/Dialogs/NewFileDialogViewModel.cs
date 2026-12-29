// Copyright Xeno Innovations, Inc. 2026
// See the LICENSE file in the project root for more information.

using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using Prism.Commands;
using Prism.Dialogs;
using Zero.Ide.Addins;
using Zero.Ide.Services.Dialogs;
using Zero.Ide.Services.Workspace;
using Zero.Ide.Templates;

namespace Zero.Ide.ViewModels.Dialogs;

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

  /// <summary>Gets the listener used to close the dialog with a result.</summary>
  public DialogCloseListener RequestClose { get; }

  /// <summary>Gets the command that cancels file creation.</summary>
  public DelegateCommand CmdCancel { get; }

  /// <summary>Gets the command that creates a file from the selected template.</summary>
  public AsyncDelegateCommand CmdCreate { get; }

  /// <summary>Gets the available file template categories.</summary>
  public IReadOnlyList<string> Categories { get; }

  /// <summary>Gets the file templates in the selected category.</summary>
  public IReadOnlyList<FileTemplate> Templates { get; private set; } = [];

  /// <summary>Gets whether file creation is in progress.</summary>
  public bool IsBusy => _busy;

  /// <summary>Gets whether a project is available for the new file.</summary>
  public bool HasProject => _project.Length > 0;

  /// <summary>Gets the label identifying the destination project.</summary>
  public string ProjectLabel => $"Add to {Path.GetFileName(_project)}";

  /// <summary>Gets the current file creation error.</summary>
  public string Error { get => _error; private set => SetProperty(ref _error, value); }

  /// <summary>Gets the proposed file name including its extension.</summary>
  public string FileName { get; private set; } = "";

  /// <summary>Gets the proposed project path or unsaved tab label.</summary>
  public string Destination => AddToProject ? Path.Combine(Path.GetDirectoryName(_project)!, FileName) : $"Unsaved tab · {FileName}";

  /// <summary>Gets or sets whether the file should be added to the current project.</summary>
  public bool AddToProject
  {
    get => _addToProject;
    set => SetProperty(ref _addToProject, value && HasProject, Refresh);
  }

  /// <summary>Gets or sets the name entered for the new file.</summary>
  public string Name
  {
    get => _name;
    set => SetProperty(ref _name, value ?? "", Refresh);
  }

  /// <summary>Gets the parent category in the project properties tree.</summary>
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

  /// <summary>Gets or sets the template used to create the file.</summary>
  public FileTemplate? SelectedTemplate
  {
    get => _selected;
    set => SetProperty(ref _selected, value, Refresh);
  }

  /// <summary>Loads the destination context and suggested file name.</summary>
  /// <param name="parameters">The project and solution context for the new file.</param>
  public void OnDialogOpened(IDialogParameters parameters)
  {
    _project = parameters.GetValue<string>(ProjectKey) ?? "";
    _solution = parameters.GetValue<string>(SolutionKey) ?? "";
    RaisePropertyChanged(nameof(HasProject));
    RaisePropertyChanged(nameof(ProjectLabel));
    AddToProject = HasProject;
    Name = parameters.GetValue<string>(EditorDialogService.FileNameKey) ?? "Untitled";
  }

  /// <summary>Prevents closing while file creation is in progress.</summary>
  /// <returns>True when file creation is idle.</returns>
  public bool CanCloseDialog() => !IsBusy;

  /// <summary>Handles dismissal after the file dialog has returned its result.</summary>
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
  /// <returns>A task that completes when file creation finishes.</returns>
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
