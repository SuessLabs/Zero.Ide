// Copyright Xeno Innovations, Inc. 2026
// See the LICENSE file in the project root for more information.

using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.IO;
using System.Threading.Tasks;
using Avalonia.Input;
using Avalonia.Platform.Storage;
using Dock.Model.Controls;
using Dock.Model.Core;
using Prism.Commands;
using Zero.Dbg;
using Zero.Ide.Addins;
using Zero.Ide.Docking;
using Zero.Ide.Events;
using Zero.Ide.Extensibility.Build;
using Zero.Ide.Extensibility.Projects;
using Zero.Ide.Input;
using Zero.Ide.Models;
using Zero.Ide.Services;

namespace Zero.Ide.ViewModels;

public partial class MainWindowViewModel : ViewModelBase, IDisposable
{
  private readonly ICompilerService? _compilerService;
  private readonly IEditorDialogService _dialogs;
  private readonly EditorViewModel _emptyEditor = new();
  private readonly IIdeEventService? _events;
  private readonly EditorExecutionCoordinator? _executionCoordinator;
  private readonly IProgramRunner? _programRunner;
  private readonly ISettingsService? _settings;
  private readonly IUpdateService? _updates;

  private EditorDocument? _activeDocument;
  private IDockable? _activeReadOnlyDocument;
  private string _buildConfiguration = BuildConstants.DebugConfiguration;
  private string _buildOutput = string.Empty;
  private EditorBuildState _buildState;
  private bool _closingForUpdate;
  private IdeCommandService? _commands;
  private bool _isBusy;
  private bool _isCheckingForUpdates;
  private bool _manifestOpen;
  private ZeroProject? _startupProject;
  private bool _startupUpdateChecked;
  private string _status = "Ready";
  private int _untitledCount = 1;

  public MainWindowViewModel(EditorViewModel editor, IEditorDialogService dialogs, ISettingsService? settings = null,
    ICompilerService? compilerService = null, IProgramRunner? programRunner = null, IUpdateService? updates = null,
    IDebugSession? debugSession = null, EditorExecutionCoordinator? executionCoordinator = null, IIdeEventService? events = null,
    RecentWorkspaceService? recentWorkspaces = null)
  {
    _dialogs = dialogs;
    _settings = settings;
    _compilerService = compilerService;
    _events = events;
    _executionCoordinator = executionCoordinator ?? (compilerService is null ? null : new EditorExecutionCoordinator(compilerService, programRunner, events));
    _programRunner = programRunner;
    _updates = updates;
    RecentWorkspaces = recentWorkspaces ?? new RecentWorkspaceService();

    settings?.SettingsChanged += (_, _) => NotifyThemeChanged();

    // -----------------------------
    // Wire-up menu/toolbar commands
    // -----------------------------

    // File Menu Commands
    CmdNew = CreateCommand(NewFileAsync);

    CmdOpen = CreateCommand(OpenAsync);
    CmdSave = CreateCommand(SaveActiveAsync, () => CanSaveActive).ObservesProperty(() => CanSaveActive);
    CmdFormatDocument = CreateCommand(FormatDocumentAsync, () => HasActiveDocument).ObservesProperty(() => HasActiveDocument);
    CmdSaveAs = CreateCommand(async () => { if (ActiveDocument is { } document) await SaveAsync(document, true); }, () => HasActiveDocument).ObservesProperty(() => HasActiveDocument);
    CmdSaveAll = CreateCommand(SaveAllAsync);

    CmdCloseDocument = CreateCommand(CloseActiveDocumentAsync, () => HasClosableDocument)
      .ObservesProperty(() => HasClosableDocument);

    CmdOpenFolder = CreateCommand(OpenFolderAsync);
    CmdNewProject = CreateCommand(NewProjectAsync);
    CmdOpenProject = CreateCommand(OpenProjectAsync);

    CmdOpenRecentWorkspace = new AsyncDelegateCommand<RecentWorkspace>(OpenRecentWorkspaceAsync,
      item => item is not null && !IsBusy && !IsDebugging)
      .ObservesProperty(() => IsBusy)
      .ObservesProperty(() => IsDebugging);

    CmdShowSolutionExplorer = CreateCommand(ShowSolutionExplorerAsync);
    CmdExit = new DelegateCommand(
      () => _dialogs.CloseWindow(),
      () => !IsBusy)
      .ObservesProperty(() => IsBusy);

    // Build Menu Commands
    CmdBuild = CreateCommand(
      () => BuildAsync(false),
      () => HasBuildTarget && _compilerService is not null)
      .ObservesProperty(() => HasBuildTarget);
    CmdBuildAndRun = CreateCommand(
      () => BuildAsync(false, true),
      () => HasBuildTarget && _compilerService is not null && _programRunner is not null)
      .ObservesProperty(() => HasBuildTarget);
    CmdRebuild = CreateCommand(
      () => BuildAsync(true),
      () => HasBuildTarget && _compilerService is not null)
      .ObservesProperty(() => HasBuildTarget);
    CmdClean = CreateCommand(
      CleanAsync,
      () => HasBuildTarget && _compilerService is not null)
      .ObservesProperty(() => HasBuildTarget);
    CmdBuildOutput = CreateCommand(
      () => _dialogs.ShowMessageAsync("Build output", BuildOutput),
      () => !string.IsNullOrEmpty(BuildOutput))
      .ObservesProperty(() => BuildOutput);

    // Tools Menu Commands
    CmdOptions = new DelegateCommand<string?>(
      async key => await ExecuteCommandAsync(() => string.IsNullOrEmpty(key)
        ? _dialogs.ShowOptionsAsync()
        : _dialogs.ShowOptionsAsync(key)),
      _ => !IsBusy && !IsDebugging)
      .ObservesProperty(() => IsBusy)
      .ObservesProperty(() => IsDebugging);

    CmdThemeSystem = CreateCommand(() => SelectThemeAsync(IdeTheme.System));
    CmdThemeLight = CreateCommand(() => SelectThemeAsync(IdeTheme.Light));
    CmdThemeDark = CreateCommand(() => SelectThemeAsync(IdeTheme.Dark));
    CmdThemeCoolSlate = CreateCommand(() => SelectThemeAsync(IdeTheme.CoolSlate));

    // Help Menu Commands
    CmdAbout = CreateCommand(_dialogs.ShowAboutAsync);
    CmdCheckForUpdates = CreateCommand(
      () => CheckForUpdatesAsync(checkOnStartup: false),
      () => _updates is not null && !IsCheckingForUpdates)
      .ObservesProperty(() => IsCheckingForUpdates);

    // ---------------
    // Initializations
    // ---------------

    InitializeDebugger(debugSession);

    CmdStart = new DelegateCommand(() => StartCommand.Execute(), () => StartCommand.CanExecute());
    CmdBuildAndRun.CanExecuteChanged += (_, _) => CmdStart.RaiseCanExecuteChanged();
    CmdDebugContinue.CanExecuteChanged += (_, _) => CmdStart.RaiseCanExecuteChanged();
    SolutionExplorer = new SolutionExplorerViewModel(
      CmdOpenFolder,
      OpenWorkspaceFileAsync,
      RenameWorkspaceFileAsync,
      RevealWorkspaceFileAsync,
      CmdOpen,
      SetWorkspaceStartupProjectAsync,
      CmdNew,
      Workspaces.IsProject,
      SetWorkspaceStartupFileAsync,
      CreateCommand(AddExistingFilesAsync),
      CreateCommand(() => RemoveFromProjectAsync(deleteFromDisk: false)),
      CreateCommand(() => RemoveFromProjectAsync(deleteFromDisk: true)),
      DropProjectFilesAsync)
    {
      CmdNewFolder = CreateCommand(() => SolutionExplorer!.BeginNewFolderAsync()),
      CmdProjectProperties = CreateCommand(OpenPropertiesAsync),
      OpenTextFile = path => OpenWorkspaceFileAsync(path, asText: Workspaces.IsProject(path)),
      CreateFolder = (parent, name) => ExecuteCommandAsync(() => CreateFolderAsync(parent, name)),
      MoveItem = MoveProjectItemAsync,
    };

    CmdSaveFolderAsSolution = CreateCommand(SaveFolderAsSolutionAsync, () => SolutionExplorer.CanSaveFolderAsSolution)
      .ObservesProperty(() => SolutionExplorer.CanSaveFolderAsSolution);

    CmdSaveSelectedManifest = CreateCommand(SaveSelectedManifestAsync, () => SolutionExplorer.IsManifestSelected)
      .ObservesProperty(() => SolutionExplorer.IsManifestSelected);

    CmdSaveSolutionAs = CreateCommand(SaveSolutionAsAsync, () => SolutionExplorer.IsSolutionSelected)
      .ObservesProperty(() => SolutionExplorer.IsSolutionSelected);

    CmdCloseFolder = CreateCommand(CloseWorkspaceAsync, () => SolutionExplorer.IsFolderOpen)
      .ObservesProperty(() => SolutionExplorer.IsFolderOpen);

    CmdCloseSolution = CreateCommand(CloseWorkspaceAsync, () => SolutionExplorer.CanCloseManifest)
      .ObservesProperty(() => SolutionExplorer.CanCloseManifest);

    // Initial active document
    editor.ReadProjectEntryText = ReadIntelliSenseProjectEntry;
    var initial = new EditorDocument(editor);
    initial.PropertyChanged += OnDocumentChanged;
    editor.PropertyChanged += OnEditorDebugPropertyChanged;
    Documents.Add(initial);
    _activeDocument = initial;

    // Docking
    DockFactory = new EditorDockFactory(this);
    Layout = DockFactory.CreateLayout();
    DockFactory.InitLayout(Layout);
    DockFactory.SetDebuggerVisible(IsDebugging);

    // Subscriptions to IDE events
    _debugStateSubscription = events?.Subscribe<DebugStateChangedEvent>(OnDebugStateChangedEventAsync);
    _buildStatusSubscription = events?.Subscribe<BuildStatusChangedEvent>(OnBuildStatusChangedEventAsync);
    _programStateSubscription = events?.Subscribe<ProgramStateChangedEvent>(OnProgramStateChangedEventAsync);
  }

  public EditorDocument? ActiveDocument => _activeDocument;

  public string BuildConfiguration
  {
    get => _buildConfiguration;
    set
    {
      if (value is null)
        return;

      if (!(_startupProject?.Configurations.ContainsKey(value) ?? BuildConstants.IsSupportedConfiguration(value)))
        throw new ArgumentException("Choose a configuration defined by the startup project.");

      SetProperty(ref _buildConfiguration, value);
    }
  }

  public IReadOnlyList<string> BuildConfigurations { get; private set; } = BuildConstants.Configurations;

  public string BuildOutput { get => _buildOutput; private set => SetProperty(ref _buildOutput, value); }

  public EditorBuildState BuildState
  {
    get => _buildState;
    private set
    {
      if (!SetProperty(ref _buildState, value))
        return;

      RaisePropertyChanged(nameof(BuildStatus));
      RaisePropertyChanged(nameof(IsBuilding));
      RaisePropertyChanged(nameof(HasBuildFailed));
      RaisePropertyChanged(nameof(HasRunFailed));
    }
  }

  public string BuildStatus => BuildState switch
  {
    EditorBuildState.Building => "Building...",
    EditorBuildState.Failed => "Build failure",
    EditorBuildState.RunFailed => "Run failure",
    _ => _debugToolbarStatus ?? (_runningPrograms.Count > 0 ? "Running..." : "Idle"),
  };

  public DelegateCommand CmdAbout { get; }

  public DelegateCommand CmdBuild { get; }

  public DelegateCommand CmdBuildAndRun { get; }

  public DelegateCommand CmdBuildOutput { get; }

  public DelegateCommand CmdCheckForUpdates { get; }

  public DelegateCommand CmdClean { get; }

  public DelegateCommand CmdCloseDocument { get; }

  public DelegateCommand CmdExit { get; }

  public DelegateCommand CmdNew { get; }

  public DelegateCommand CmdOpen { get; }

  public DelegateCommand CmdOpenFolder { get; }

  public DelegateCommand<string?> CmdOptions { get; }

  public DelegateCommand CmdRebuild { get; }

  public DelegateCommand CmdSave { get; }

  public DelegateCommand CmdSaveAll { get; }

  public DelegateCommand CmdSaveAs { get; }

  public DelegateCommand CmdShowSolutionExplorer { get; }

  /// <summary>Runs the startup project with F5, or routes F5 to the debugger for a loose file or active session.</summary>
  public DelegateCommand CmdStart { get; }

  public DelegateCommand CmdThemeCoolSlate { get; }

  public DelegateCommand CmdThemeDark { get; }

  public DelegateCommand CmdThemeLight { get; }

  public DelegateCommand CmdThemeSystem { get; }

  /// <summary>Gets the F5 gesture when it starts or continues debugging.</summary>
  public KeyGesture? DebugContinueGesture => RunProjectOnF5 ? null : EditorKeyGestures.CompileBuildAndRun;

  public EditorDockFactory DockFactory { get; }

  public ObservableCollection<EditorDocument> Documents { get; } = [];

  public EditorViewModel Editor => ActiveDocument?.Editor ?? _emptyEditor;

  public bool HasActiveDocument => ActiveDocument is not null;

  public bool HasBuildFailed => BuildState == EditorBuildState.Failed;

  /// <summary>Gets whether there is a startup project or a loose editor document to build.</summary>
  public bool HasBuildTarget => _manifestOpen ? _startupProject is not null : HasActiveDocument;

  /// <summary>Gets whether the active source or comparison tab can be closed.</summary>
  public bool HasClosableDocument => HasActiveDocument || _activeReadOnlyDocument is not null;

  public bool HasRunFailed => BuildState == EditorBuildState.RunFailed;

  public bool IsBuilding => BuildState == EditorBuildState.Building;

  /// <summary>Gets a value indicating whether an operation is currently in progress.</summary>
  public bool IsBusy
  {
    get => _isBusy;
    private set => SetProperty(ref _isBusy, value);
  }

  /// <summary>Gets whether an update check or installation is in progress.</summary>
  public bool IsCheckingForUpdates
  {
    get => _isCheckingForUpdates;
    private set => SetProperty(ref _isCheckingForUpdates, value);
  }

  public bool IsCoolSlateTheme => _settings?.Ide.Theme == IdeTheme.CoolSlate;

  public bool IsDarkTheme => _settings?.Ide.Theme == IdeTheme.Dark;

  public bool IsLightTheme => _settings?.Ide.Theme == IdeTheme.Light;

  public bool IsSystemTheme => (_settings?.Ide.Theme ?? IdeTheme.System) == IdeTheme.System;

  public IRootDock Layout { get; }

  /// <summary>Gets the F5 gesture when it runs the startup project without debugging.</summary>
  public KeyGesture? ProjectRunGesture => RunProjectOnF5 ? EditorKeyGestures.CompileBuildAndRun : null;

  public SolutionExplorerViewModel SolutionExplorer { get; }

  public string Status
  {
    get => _status;
    private set => SetProperty(ref _status, value);
  }

  public string Title => ActiveDocument is { } document ? $"{document.DisplayTitle} — Zero IDE" : "Zero IDE";

  /// <summary>Shared by this window's controls, key bindings and add-in context.</summary>
  internal IdeCommandService Commands => _commands ??= new(this);

  /// <summary>Gets the event service used to connect the desktop shell to add-in build notifications.</summary>
  internal IIdeEventService? Events => _events;

  internal ISettingsService? SettingsService => _settings;

  internal ProjectWorkspaceLoader Workspaces => _executionCoordinator?.Workspaces ?? AddinHost.Default.Workspaces;

  private bool RunProjectOnF5 => (_manifestOpen || TargetBinding is { SupportsDebugging: false }) && !IsDebugging;

  private DelegateCommand StartCommand => RunProjectOnF5 ? CmdBuildAndRun : CmdDebugContinue;

  private IProjectBinding? TargetBinding =>
        Workspaces.Bindings.Compiler(_startupProject?.EntryPath ?? ActiveDocument?.File?.TryGetLocalPath() ?? ActiveDocument?.Editor.FileName);

  public void ActivateDocument(EditorDocument document)
  {
    if (!Documents.Contains(document) ||
        ReferenceEquals(_activeDocument, document))
      return;

    _activeDocument = document;
    _activeReadOnlyDocument = null;
    NotifyActiveDocumentChanged();
  }

  public async Task<bool> CanCloseAsync()
  {
    if (_closingForUpdate)
    {
      DockFactory.ApproveApplicationClose();
      return true;
    }

    if (IsBusy)
      return false;

    IsBusy = true;

    try
    {
      if (!await ConfirmSaveAsync())
        return false;

      if (_debugSession is not null)
        await _debugSession.StopAsync();

      DockFactory.ApproveApplicationClose();
      return true;
    }
    catch (Exception ex)
    {
      await _dialogs.ShowMessageAsync("Unable to close document", ex.Message);
      return false;
    }
    finally
    {
      IsBusy = false;
    }
  }

  public Task<bool> CloseDocumentAsync(EditorDocument document) => CloseDocumentsAsync([document]);

  public Task<bool> CloseDocumentsAsync(IReadOnlyList<EditorDocument> documents) => CloseTabsAsync(documents, []);

  /// <summary>Loads a solution or project as a workspace, or opens another file in the editor.</summary>
  /// <param name="path">The local path to the solution, project, or file.</param>
  /// <returns>A task that completes when the open request has been handled.</returns>
  public Task OpenWorkspaceFileAsync(string path) => OpenWorkspaceFileAsync(path, asText: false);

  /// <summary>Activates a read-only tab and clears the active source editor.</summary>
  internal void ActivateReadOnlyDocument(IDockable document)
  {
    if (ReferenceEquals(_activeReadOnlyDocument, document))
      return;

    _activeDocument = null;
    _activeReadOnlyDocument = document;
    NotifyActiveDocumentChanged();
  }

  /// <summary>Starts one automatic update check when enabled in the saved settings.</summary>
  internal Task CheckForUpdatesOnStartupAsync()
  {
    if (_startupUpdateChecked || _disposed)
      return Task.CompletedTask;

    _startupUpdateChecked = true;

    return _settings?.Ide.CheckForUpdatesOnStartup == true
      ? CheckForUpdatesAsync(checkOnStartup: true)
      : Task.CompletedTask;
  }

  internal async Task<bool> CloseTabsAsync(IReadOnlyList<EditorDocument> documents, IReadOnlyList<ProjectPropertiesDocument> properties)
  {
    if (IsBusy || IsDebugging)
      return false;

    IsBusy = true;

    try
    {
      return await ConfirmAndCloseDocumentsAsync(documents, properties);
    }
    catch (Exception ex)
    {
      await _dialogs.ShowMessageAsync("Unable to close document", ex.Message);
      return false;
    }
    finally
    {
      IsBusy = false;
    }
  }

  /// <summary>Clears a closed read-only tab if another document has yet to take focus.</summary>
  internal void OnReadOnlyDocumentClosed(IDockable document)
  {
    if (!ReferenceEquals(_activeReadOnlyDocument, document))
      return;

    _activeReadOnlyDocument = null;
    NotifyActiveDocumentChanged();
  }

  /// <summary>
  ///   Removes the startup placeholder document when the only open document is an
  ///   unmodified, empty, untitled document with no associated file.
  /// </summary>
  internal void RemoveStartupPlaceholder()
  {
    if (Documents is [var document] &&
        document.File is null &&
        document.Editor.FileName == "Untitled" &&
        document.Editor.Text.Length == 0 &&
       !document.IsModified)
    {
      RemoveDocument(document);
    }
  }

  /// <summary>
  ///   Configures an editor document for project text access and change notifications, then adds it to the document
  ///   collection and docking layout.
  /// </summary>
  /// <remarks>Subscribes document and editor property change handlers before adding the document to
  /// application-managed containers.</remarks>
  /// <param name="document">The editor document to initialize and add.</param>
  private void AddDocument(EditorDocument document)
  {
    document.Editor.ReadProjectEntryText = ReadIntelliSenseProjectEntry;
    document.PropertyChanged += OnDocumentChanged;
    document.Editor.PropertyChanged += OnEditorDebugPropertyChanged;

    Documents.Add(document);
    DockFactory.AddDocument(document);
  }

  /// <summary>
  ///   Builds the startup project or active document using the selected configuration and execution mode, and updates build state, status,
  ///   and output for build, run, and failure outcomes.
  /// </summary>
  /// <remarks>If debugging is requested, debug execution mode is used and takes precedence over run mode.</remarks>
  /// <param name="cleanFirst">Indicates whether to clean build artifacts before compiling.</param>
  /// <param name="runAfterBuild">Indicates whether to run the compiled output after a successful build.</param>
  /// <param name="debugAfterBuild">Indicates whether to start debugging after a successful build.</param>
  /// <returns>A task that represents the asynchronous build operation.</returns>
  private async Task BuildAsync(bool cleanFirst, bool runAfterBuild = false, bool debugAfterBuild = false)
  {
    try
    {
      var document = ActiveDocument;
      if (_startupProject is { } startup && !await SavePendingProjectAsync(startup.Path))
        return;

      var project = _startupProject;
      if (!HasBuildTarget)
        return;

      var editor = document?.Editor;
      var configuration = debugAfterBuild && project is null ? BuildConstants.DebugConfiguration : BuildConfiguration;
      var options = project?.Configurations[configuration];
      var mode = debugAfterBuild ? BuildExecutionMode.Debug : runAfterBuild ? BuildExecutionMode.Run : BuildExecutionMode.Build;

      string CompilerPath(IProjectBinding binding)
      {
        if (binding.OptionsKey is null)
          binding = Workspaces.Bindings.DefaultBinding;

        var settings = _settings
          ?? editor?.SettingsService
          ?? Editor.SettingsService;

        var path = binding.OptionsKey is { } key
          ? settings?.ReadAddinOptions(key)?.GetValueOrDefault("Path")
          : null;

        return string.IsNullOrWhiteSpace(path)
          ? binding.DefaultCompilerPath
          : path;
      }

      var target = TargetBinding ?? Workspaces.Bindings.DefaultBinding;

      var request = new EditorExecutionRequest(
        CompilerPath(target),
        configuration,
        cleanFirst,
        mode,
        SaveSourceAsync: async () =>
        {
          if (project is not null)
            return await SaveProjectSourcesAsync(project) ? project.EntryPath : null;

          if ((document!.File is null || editor!.IsModified) && !await SaveAsync(document, false))
            return null;

          return document.File?.TryGetLocalPath()
            ?? throw new InvalidOperationException("Building requires a saved local file.");
        }, StartDebuggerAsync: LaunchDebuggerAsync, ProjectOptions: options)
      { OptionsKey = target.OptionsKey, ResolveCompilerPath = CompilerPath };

      var outcome = await _executionCoordinator!.ExecuteAsync(request, update =>
      {
        if (update.Stage == BuildExecutionStage.Build)
        {
          PublishBuildState(EditorBuildState.Building);
          BuildOutput = Status = $"Building {(project is null ? editor!.FileName : Path.GetFileName(project.Path))} ({configuration})";
        }
        else if (update.Stage == BuildExecutionStage.Built)
        {
          PublishBuildState(EditorBuildState.Idle);
          BuildOutput = update.Compilation!.Output + Environment.NewLine + $"Compiler exit code: {update.Compilation.ExitCode}";
          Status = $"Build succeeded: {update.Compilation.OutputPath}";
        }
        else if (update.Stage == BuildExecutionStage.Completed && mode == BuildExecutionMode.Run)
        {
          Status = $"Started {update.Compilation!.OutputPath}";
          BuildOutput += Environment.NewLine + Status;
        }
      });

      if (outcome.Stage == BuildExecutionStage.Failed)
      {
        if (outcome.Error is { } error)
        {
          await ReportBuildFailureAsync(error);
        }
        else
        {
          PublishBuildState(EditorBuildState.Failed);
          Status = "Build failed";
          BuildOutput = outcome.Compilation!.Output + Environment.NewLine + $"Compiler exit code: {outcome.Compilation.ExitCode}";
          await _dialogs.ShowMessageAsync("Build failure", BuildOutput);
        }
      }
      else if (outcome.Stage == BuildExecutionStage.RunFailed)
      {
        PublishBuildState(EditorBuildState.RunFailed);
        Status = "Run failed";
        BuildOutput += Environment.NewLine + outcome.Error!.Message;
        await _dialogs.ShowMessageAsync("Run failure", outcome.Error.Message);
      }
    }
    catch (Exception ex)
    {
      await ReportBuildFailureAsync(ex);
    }
  }

  /// <summary>Checks for an update and asks before downloading and installing it.</summary>
  /// <param name="checkOnStartup">Whether to check in the background and only prompt when an update is available.</param>
  private async Task CheckForUpdatesAsync(bool checkOnStartup)
  {
    if (_updates is null || IsCheckingForUpdates)
      return;

    if (!_updates.IsSupported)
    {
      if (!checkOnStartup)
        await _dialogs.ShowMessageAsync(
          "Check for updates",
          "Installing updates from the IDE currently requires Windows x64. Use your platform's installer or package manager to update the IDE and compiler.");

      return;
    }

    IsCheckingForUpdates = true;
    var handlingStartupUpdate = false;

    try
    {
      if (!checkOnStartup)
        Status = "Checking for updates...";

      var update = await _updates.CheckAsync(_settings?.Ide.IncludePrereleaseUpdates == true);
      if (_disposed)
        return;

      if (update is null)
      {
        if (!checkOnStartup)
        {
          Status = "Zero IDE is up to date";
          await _dialogs.ShowMessageAsync(
            "Check for updates",
            "You are running the latest available Zero IDE installer version.");
        }

        return;
      }

      if (checkOnStartup)
      {
        if (IsBusy || IsDebugging)
          return;

        handlingStartupUpdate = true;
        IsBusy = true;
      }

      if (!await _dialogs.ConfirmUpdateAsync(_updates.CurrentVersion, update.Version))
      {
        Status = "Update canceled";
        return;
      }

      Status = "Downloading and verifying update...";
      var download = await _updates.DownloadAsync(update);
      if (!await ConfirmSaveAsync())
      {
        Status = "Update canceled";
        return;
      }

      _updates.LaunchInstaller(download);
      // The installer waits for our PID before touching IDE or compiler files.
      _closingForUpdate = true;
      Status = "Starting update installer...";
      _dialogs.CloseWindow();
    }
    catch (System.ComponentModel.Win32Exception ex) when (ex.NativeErrorCode == 1223)
    {
      _closingForUpdate = false;
      Status = "Update canceled"; // UAC was declined; leave the document open.
    }
    catch (Exception ex)
    {
      if (_disposed || (checkOnStartup && !handlingStartupUpdate))
      {
        System.Diagnostics.Trace.TraceWarning("Update check failed: {0}", ex.Message);
        return;
      }

      _closingForUpdate = false;
      Status = "Update failed";
      await _dialogs.ShowMessageAsync("Unable to update Zero IDE", ex.Message);
    }
    finally
    {
      IsCheckingForUpdates = false;
      if (handlingStartupUpdate)
        IsBusy = false;
    }
  }

  private async Task CleanAsync()
  {
    try
    {
      if (_startupProject is { } startup && !await SavePendingProjectAsync(startup.Path))
        return;

      var sourcePath = _startupProject?.EntryPath ?? ActiveDocument?.File?.TryGetLocalPath()
        ?? throw new InvalidOperationException("Open or save a local source file before cleaning.");

      if (_startupProject is { } project)
        _compilerService!.Clean(sourcePath, BuildConfiguration, project.Configurations[BuildConfiguration]);
      else
        _compilerService!.Clean(sourcePath, BuildConfiguration);

      PublishBuildState(EditorBuildState.Idle);
      BuildOutput = Status = $"Cleaned {Path.GetFileName(sourcePath)} ({BuildConfiguration})";
    }
    catch (Exception ex)
    {
      await ReportBuildFailureAsync(ex);
    }
  }

  /// <summary>Closes the active tab and prompts for any unsaved source changes.</summary>
  private async Task CloseActiveDocumentAsync()
  {
    if (_activeReadOnlyDocument is ProjectPropertiesDocument properties)
      await ConfirmAndCloseDocumentsAsync([], [properties]);
    else if (_activeReadOnlyDocument is { } readOnlyDocument)
      DockFactory.RemoveReadOnlyDocument(readOnlyDocument);
    else if (ActiveDocument is { } document && await ConfirmSaveAsync(document))
      RemoveDocument(document);
  }

  /// <summary>Confirms the entire group before removing any tabs so cancellation keeps the group intact.</summary>
  /// <param name="documents">Snapshot of the tabs to close while the caller owns the busy state.</param>
  /// <returns>True when all requested tabs have closed.</returns>
  private async Task<bool> ConfirmAndCloseDocumentsAsync(IReadOnlyList<EditorDocument> documents, IReadOnlyList<ProjectPropertiesDocument> properties)
  {
    if (!await ConfirmPropertiesAsync(properties))
      return false;

    foreach (var document in documents)
    {
      if (Documents.Contains(document) && !await ConfirmSaveAsync(document))
        return false;
    }

    foreach (var page in properties)
    {
      _properties.Remove(page);
      DockFactory.RemoveReadOnlyDocument(page);
    }

    foreach (var document in documents)
    {
      if (Documents.Contains(document))
        RemoveDocument(document);
    }

    return true;
  }

  private async Task<bool> ConfirmSaveAsync()
  {
    if (!await ConfirmPropertiesAsync(_properties))
      return false;

    foreach (var document in new List<EditorDocument>(Documents))
    {
      if (!await ConfirmSaveAsync(document))
        return false;
    }

    return true;
  }

  private async Task<bool> ConfirmSaveAsync(EditorDocument document)
  {
    if (!document.Editor.IsModified)
      return true;

    DockFactory.Activate(document);

    return await _dialogs.ConfirmSaveAsync(document.Editor.FileName) switch
    {
      SaveChangesChoice.Save => await SaveAsync(document, false),
      SaveChangesChoice.Discard => true,
      _ => false,
    };
  }

  /// <summary>Creates a DelegateCommand for an asynchronous operation with optional execution gating.</summary>
  /// <remarks>The command is executable only when IsBusy is false, IsDebugging is false, and canExecute does not return false.</remarks>
  /// <param name="action">Asynchronous operation to invoke when the command executes.</param>
  /// <param name="canExecute">Optional predicate that determines whether execution is allowed.</param>
  /// <returns>
  ///   A DelegateCommand that executes the operation through ExecuteCommandAsync and reevaluates
  ///   command availability when IsBusy or IsDebugging changes.
  /// </returns>
  private DelegateCommand CreateCommand(Func<Task> action, Func<bool>? canExecute = null) =>
    new DelegateCommand(
      async () => await ExecuteCommandAsync(action, canExecute),
      () => !IsBusy && !IsDebugging && canExecute?.Invoke() != false)
    .ObservesProperty(() => IsBusy)
    .ObservesProperty(() => IsDebugging);

  /// <summary>
  ///   Executes an asynchronous command when execution is allowed, manages busy state for the operation,
  ///   and reports failures through the status message and dialog service.
  /// </summary>
  /// <remarks>
  ///   Execution is skipped when the instance is already busy, currently debugging, or when the predicate
  ///   returns false. The busy state is always cleared after execution, including when an exception is thrown.
  /// </remarks>
  /// <param name="action">The asynchronous operation to execute.</param>
  /// <param name="canExecute">
  ///   An optional predicate that determines whether the operation can run. If omitted, execution is
  ///   allowed unless the instance is busy or debugging.
  /// </param>
  /// <returns>A task that represents the asynchronous command execution.</returns>
  private async Task ExecuteCommandAsync(Func<Task> action, Func<bool>? canExecute = null)
  {
    if (IsBusy || IsDebugging || canExecute?.Invoke() == false)
      return;

    IsBusy = true;

    try
    {
      await action();
    }
    catch (Exception ex)
    {
      Status = "Operation failed";
      await _dialogs.ShowMessageAsync("Operation failed", ex.Message);
    }
    finally
    {
      IsBusy = false;
    }
  }

  private void NotifyActiveDocumentChanged()
  {
    RaiseStartGesturesChanged();
    RaisePropertyChanged(nameof(ActiveDocument));
    RaisePropertyChanged(nameof(Editor));
    RaisePropertyChanged(nameof(HasActiveDocument));
    RaisePropertyChanged(nameof(CanSaveActive));
    RaisePropertyChanged(nameof(HasBuildTarget));
    RaisePropertyChanged(nameof(HasClosableDocument));
    RaisePropertyChanged(nameof(Title));
  }

  private void NotifyThemeChanged()
  {
    RaisePropertyChanged(nameof(IsSystemTheme));
    RaisePropertyChanged(nameof(IsLightTheme));
    RaisePropertyChanged(nameof(IsDarkTheme));
    RaisePropertyChanged(nameof(IsCoolSlateTheme));
  }

  private void OnDocumentChanged(object? sender, PropertyChangedEventArgs e)
  {
    if (e.PropertyName is nameof(EditorDocument.Title) or nameof(EditorDocument.IsModified))
    {
      RaisePropertyChanged(nameof(Title));

      if (sender is EditorDocument document)
        DockFactory.UpdateWindowTitle(document);
    }
  }

  private async Task OpenAsync()
  {
    var files = await _dialogs.OpenFilesAsync();
    foreach (var file in files)
    {
      if (Workspaces.IsManifest(file.Name))
      {
        var path = file.TryGetLocalPath()
          ?? throw new InvalidOperationException("Open a local solution or project file.");

        if (!await OpenManifestAsync(path))
          return;
      }
      else
        await OpenDocumentAsync(file);
    }
  }

  private async Task OpenDocumentAsync(IStorageFile file)
  {
    var comparison = OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
    foreach (var document in Documents)
    {
      if (document.File is { } open && string.Equals(open.Path.AbsoluteUri, file.Path.AbsoluteUri, comparison))
      {
        DockFactory.Activate(document);
        return;
      }
    }

    var (text, encoding, contentsHash) = await EditorFile.ReadAsync(file);

    var editor = new EditorViewModel(_settings);
    editor.Load(text, file.Name);
    editor.ProjectFormatting = FormattingFor(file.TryGetLocalPath());
    AddDocument(new EditorDocument(editor) { File = file, FileEncoding = encoding, SavedContentsHash = contentsHash });
    Status = $"Opened {file.Name}";
  }

  private async Task OpenFolderAsync()
  {
    var path = await _dialogs.OpenFolderAsync();
    if (path is not null)
      await OpenWorkspaceFolderAsync(path);
  }

  /// <summary>Opens a local file with optional text editing for workspace manifests.</summary>
  /// <param name="path">The local path to open.</param>
  /// <param name="asText">True to edit a manifest as text while keeping the current workspace open.</param>
  /// <returns>A task that completes after handling the request or immediately if busy or debugging.</returns>
  private async Task OpenWorkspaceFileAsync(string path, bool asText)
  {
    if (IsBusy || IsDebugging)
      return;

    IsBusy = true;

    try
    {
      if (!asText && Workspaces.IsManifest(path))
      {
        await OpenManifestAsync(path);
        return;
      }

      var file = await _dialogs.GetLocalFileAsync(path)
        ?? throw new FileNotFoundException("The workspace file is unavailable.", path);

      await OpenDocumentAsync(file);
    }
    catch (Exception ex)
    {
      await _dialogs.ShowMessageAsync("Unable to open workspace file", ex.Message);
    }
    finally
    {
      IsBusy = false;
    }
  }

  private void RemoveDocument(EditorDocument document)
  {
    document.PropertyChanged -= OnDocumentChanged;
    document.Editor.PropertyChanged -= OnEditorDebugPropertyChanged;
    DockFactory.RemoveDocument(document);
    Documents.Remove(document);

    if (ReferenceEquals(_activeDocument, document))
    {
      _activeDocument = Documents.Count > 0 ? Documents[Documents.Count - 1] : null;
      if (_activeDocument is not null)
        DockFactory.Activate(_activeDocument);
    }

    document.Dispose();
    NotifyActiveDocumentChanged();
  }

  private async Task ReportBuildFailureAsync(Exception exception)
  {
    PublishBuildState(EditorBuildState.Failed);
    Status = "Build failed";
    BuildOutput = exception.Message;

    await _dialogs.ShowMessageAsync("Build failure", BuildOutput);
  }

  private async Task SaveAllAsync()
  {
    foreach (var page in _properties)
      if (page.IsModified && !await SavePropertiesAsync(page))
        return;

    var active = ActiveDocument;
    try
    {
      foreach (var document in new List<EditorDocument>(Documents))
      {
        if (!document.Editor.IsModified)
          continue;

        if (document.File is null)
          DockFactory.Activate(document);

        if (!await SaveAsync(document, false))
          return;
      }
    }
    finally
    {
      if (active is not null && Documents.Contains(active))
        DockFactory.Activate(active);
    }
  }

  private async Task<bool> SaveAsync(EditorDocument document, bool saveAs)
  {
    var editor = document.Editor;
    var currentPath = document.File?.TryGetLocalPath();
    var file = saveAs || currentPath is null ? await _dialogs.SaveFileAsync(editor.FileName) : document.File;

    if (file is null)
      return false;

    var comparison = OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
    foreach (var other in Documents)
    {
      if (!ReferenceEquals(other, document) && other.File is { } open &&
          string.Equals(open.Path.AbsoluteUri, file.Path.AbsoluteUri, comparison))
        throw new InvalidOperationException("That file is already open in another tab. Save that tab or choose a different file name.");
    }

    var path = file.TryGetLocalPath()
      ?? throw new IOException("Choose a local file to save your changes.");

    var properties = _properties.Find(page => SameSource(page.ProjectPath, path));
    if (properties?.IsModified == true)
      return ProjectSaveConflict(path, "Project Properties");

    if (editor.Settings.TrimTrailingWhitespaceOnSave)
      editor.TrimTrailingWhitespace();

    var text = editor.Text;
    var loadedProject = properties != null || (Workspaces.IsProject(path) && SolutionExplorer.CanCloseManifest &&
      SolutionExplorer.Roots.Count > 0 && FindProjectNode(SolutionExplorer.Roots[0], path) != null);
    var snapshot = loadedProject ? Workspaces.ParseProject(path, text) : default;
    var sameFile = string.Equals(currentPath, path, comparison);
    var contentsHash = await EditorFile.WriteAsync(path, text, document.FileEncoding,
      sameFile ? document.SavedContentsHash : null);

    document.File = file;
    editor.ProjectFormatting = FormattingFor(path);
    document.SavedContentsHash = contentsHash;
    editor.MarkSaved(file.Name, text);
    if (loadedProject)
    {
      properties?.Reload(snapshot.Root, snapshot.Project);
      RefreshSavedProject(path);
    }

    Status = $"Saved {file.Name}";

    return true;
  }

  private Task SelectThemeAsync(IdeTheme theme)
  {
    try
    {
      if (_settings is null)
        throw new InvalidOperationException("Settings are unavailable.");

      _settings.Save(_settings.Ide with { Theme = theme });
      return Task.CompletedTask;
    }
    finally
    {
      NotifyThemeChanged();
    }
  }

  private Task ShowSolutionExplorerAsync()
  {
    DockFactory.ShowSolutionExplorer();
    return Task.CompletedTask;
  }
}
