// Copyright 2026-2027 Xeno Innovations, Inc.
// See the LICENSE file in the project root for more information.
// File: MainWindowViewModel.cs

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
using Zero.Ide.Commands;
using Zero.Ide.Core.Models;
using Zero.Ide.Core.Services;
using Zero.Ide.Docking;
using Zero.Ide.Events;
using Zero.Ide.Extensibility.Build;
using Zero.Ide.Extensibility.Projects;
using Zero.Ide.Input;
using Zero.Ide.Models;
using Zero.Ide.Services.Build;
using Zero.Ide.Services.Dialogs;
using Zero.Ide.Services.Editor;
using Zero.Ide.Services.Events;
using Zero.Ide.Services.Execution;
using Zero.Ide.Services.Updates;
using Zero.Ide.Services.Workspace;
using Zero.Ide.ViewModels.Editor;
using Zero.Ide.ViewModels.Workspace;
using static Zero.Ide.Services.Workspace.ProjectWorkspaceLoader;

namespace Zero.Ide.ViewModels;

/// <summary>Wires shell commands and services, manages the active editor and document saves, and starts builds and runs.</summary>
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
  private string? _chordPrompt;
  private bool _closingForUpdate;
  private IdeCommandService? _commands;
  private bool _isBusy;
  private bool _isCheckingForUpdates;
  private bool _manifestOpen;
  private ZeroProject? _startupProject;
  private bool _startupUpdateChecked;
  private string _status = "Ready";
  private int _untitledCount = 1;

  /// <summary>Connects the shell to editing, workspace, build and debugging services.</summary>
  /// <param name="editor">The editor used to initialize the shell.</param>
  /// <param name="dialogs">The service for file selection and user prompts.</param>
  /// <param name="settings">The service that supplies IDE preferences.</param>
  /// <param name="compilerService">The compiler used for build requests.</param>
  /// <param name="programRunner">The service that launches compiled programs.</param>
  /// <param name="updates">The service that checks for IDE updates.</param>
  /// <param name="debugSession">The debugger session to observe.</param>
  /// <param name="executionCoordinator">The coordinator for build and run requests.</param>
  /// <param name="events">The service that distributes IDE events.</param>
  /// <param name="recentWorkspaces">The store for recently opened workspaces.</param>
  /// <param name="workspaceState">Optional user-local session and recovery store.</param>
  public MainWindowViewModel(EditorViewModel editor, IEditorDialogService dialogs, ISettingsService? settings = null,
    ICompilerService? compilerService = null, IProgramRunner? programRunner = null, IUpdateService? updates = null,
    IDebugSession? debugSession = null, EditorExecutionCoordinator? executionCoordinator = null, IIdeEventService? events = null,
    RecentWorkspaceService? recentWorkspaces = null, WorkspaceStateStore? workspaceState = null)
  {
    _sessions = workspaceState;
    _dialogs = dialogs;
    _settings = settings;
    var preferences = settings?.Ide ?? IdeSettings.Default;
    Shortcuts = KeyboardShortcuts.Read(preferences, preferences.VisualStudioKeyboard);
    _compilerService = compilerService;
    _events = events;
    _executionCoordinator = executionCoordinator ?? (compilerService is null ? null : new EditorExecutionCoordinator(compilerService, programRunner, events));
    _programRunner = programRunner;
    _updates = updates;
    RecentWorkspaces = recentWorkspaces ?? new RecentWorkspaceService();

    settings?.SettingsChanged += OnSettingsChanged;

    // -----------------------------
    // Wire-up menu/toolbar commands
    // -----------------------------

    Search = new SearchViewModel(this);
    FindResults = new FindResultsViewModel(this);
    CmdGoToDefinition = SymbolCommand(SymbolAction.Definition);
    CmdFindAllReferences = SymbolCommand(SymbolAction.References);
    CmdRenameSymbol = SymbolCommand(SymbolAction.Rename);
    CmdToggleBookmark = EditorCommand(() => Editor.ToggleBookmark(Editor.CaretLine));
    CmdNextBookmark = EditorCommand(() => NavigateBookmark(1));
    CmdPreviousBookmark = EditorCommand(() => NavigateBookmark(-1));
    CmdClearBookmarks = EditorCommand(ClearBookmarks);
    CmdToggleFold = LanguageCommand(() => Editor.Fold(null));
    CmdFoldAll = LanguageCommand(() => Editor.Fold(true));
    CmdUnfoldAll = LanguageCommand(() => Editor.Fold(false));
    CmdInsertSnippet = LanguageCommand(() => Editor.InsertSnippet(), requiresWrite: true);
    CmdNavigateBack = CreateCommand(() => NavigateHistoryAsync(_back, _forward), () => _back.Count > 0);
    CmdNavigateForward = CreateCommand(() => NavigateHistoryAsync(_forward, _back), () => _forward.Count > 0);
    ErrorList = new ErrorListViewModel(OpenDiagnosticAsync);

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
    CmdBuildOutput = new DelegateCommand(ShowOutput);

    CmdFindResults = new DelegateCommand(ShowFindResults);
    CmdErrorList = new DelegateCommand(ShowErrors);
    CmdCancelBuild = new DelegateCommand(CancelBuild, () => _buildCancellation is { IsCancellationRequested: false });
    CmdNextDiagnostic = new DelegateCommand(async () => await ErrorList.NavigateAsync(1));
    CmdPreviousDiagnostic = new DelegateCommand(async () => await ErrorList.NavigateAsync(-1));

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
      IsWorkspaceBusy = () => IsBusy,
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
    _diagnosticsSubscription = events?.Subscribe<BuildCompletedEvent>(OnBuildCompletedAsync);
    _programStateSubscription = events?.Subscribe<ProgramStateChangedEvent>(OnProgramStateChangedEventAsync);
  }

  /// <summary>Gets the active text document, if any.</summary>
  public EditorDocument? ActiveDocument => _activeDocument;

  /// <summary>Gets or sets the named configuration used for builds.</summary>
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

  /// <summary>Gets the available build configuration names.</summary>
  public IReadOnlyList<string> BuildConfigurations { get; private set; } = BuildConstants.Configurations;

  /// <summary>Gets or sets the output from the latest build or run.</summary>
  public string BuildOutput
  {
    get => _buildOutput;
    private set { if (SetProperty(ref _buildOutput, value)) Output.Text = value; }
  }

  /// <summary>Gets the current build and run state.</summary>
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

  /// <summary>Gets the short status label for the current build state.</summary>
  public string BuildStatus => BuildState switch
  {
    EditorBuildState.Building => "Building...",
    EditorBuildState.Failed => "Build failure",
    EditorBuildState.RunFailed => "Run failure",
    _ => _debugToolbarStatus ?? (_runningPrograms.Count > 0 ? "Running..." : "Idle"),
  };

  /// <summary>Gets the command that opens About.</summary>
  public DelegateCommand CmdAbout { get; }

  /// <summary>Gets the command that builds the current target.</summary>
  public DelegateCommand CmdBuild { get; }

  /// <summary>Gets the command that builds and runs the current target.</summary>
  public DelegateCommand CmdBuildAndRun { get; }

  /// <summary>Gets the command that shows the build output.</summary>
  public DelegateCommand CmdBuildOutput { get; }

  /// <summary>Gets the command that checks for IDE updates.</summary>
  public DelegateCommand CmdCheckForUpdates { get; }

  /// <summary>Gets the command that cleans the build outputs.</summary>
  public DelegateCommand CmdClean { get; }

  /// <summary>Gets the command that closes the selected document.</summary>
  public DelegateCommand CmdCloseDocument { get; }

  /// <summary>Gets the command that requests application shutdown.</summary>
  public DelegateCommand CmdExit { get; }

  /// <summary>Gets the command that opens the new file dialog.</summary>
  public DelegateCommand CmdNew { get; }

  /// <summary>Gets the command that opens the file picker.</summary>
  public DelegateCommand CmdOpen { get; }

  /// <summary>Gets the command that opens a folder as a workspace.</summary>
  public DelegateCommand CmdOpenFolder { get; }

  /// <summary>Gets the command that opens IDE options for the requested category.</summary>
  public DelegateCommand<string?> CmdOptions { get; }

  /// <summary>Gets the command that rebuilds the current target.</summary>
  public DelegateCommand CmdRebuild { get; }

  /// <summary>Gets the command that saves the active text or properties tab.</summary>
  public DelegateCommand CmdSave { get; }

  /// <summary>Gets the command that saves all modified documents.</summary>
  public DelegateCommand CmdSaveAll { get; }

  /// <summary>Gets the command that saves the active file under a chosen name.</summary>
  public DelegateCommand CmdSaveAs { get; }

  /// <summary>Gets the command that shows Solution Explorer.</summary>
  public DelegateCommand CmdShowSolutionExplorer { get; }

  /// <summary>Runs the startup project with F5, or routes F5 to the debugger for a loose file or active session.</summary>
  public DelegateCommand CmdStart { get; }

  /// <summary>Gets the command that selects the Cool Slate theme.</summary>
  public DelegateCommand CmdThemeCoolSlate { get; }

  /// <summary>Gets the command that selects the dark theme.</summary>
  public DelegateCommand CmdThemeDark { get; }

  /// <summary>Gets the command that selects the light theme.</summary>
  public DelegateCommand CmdThemeLight { get; }

  /// <summary>Gets the command that selects the system theme.</summary>
  public DelegateCommand CmdThemeSystem { get; }

  /// <summary>Gets the active start shortcut when it starts or continues debugging.</summary>
  public KeyboardShortcut? DebugContinueGesture => RunProjectOnF5 ? null : Shortcuts["CompileBuildAndRun"];

  /// <summary>Gets the factory managing the shell docking layout.</summary>
  public EditorDockFactory DockFactory { get; }

  /// <summary>Gets the open text editor tabs.</summary>
  public ObservableCollection<EditorDocument> Documents { get; } = [];

  /// <summary>Gets the active editor or the empty editor when no file is selected.</summary>
  public EditorViewModel Editor => ActiveDocument?.Editor ?? _emptyEditor;

  /// <summary>Gets whether a text document is active.</summary>
  public bool HasActiveDocument => ActiveDocument is not null;

  /// <summary>Gets whether the last build failed.</summary>
  public bool HasBuildFailed => BuildState == EditorBuildState.Failed;

  /// <summary>Gets whether there is a startup project or a loose editor document to build.</summary>
  public bool HasBuildTarget => _manifestOpen ? _startupProject is not null : HasActiveDocument;

  /// <summary>Gets whether the active source or comparison tab can be closed.</summary>
  public bool HasClosableDocument => HasActiveDocument || _activeReadOnlyDocument is not null;

  /// <summary>Gets whether launching or running the target failed.</summary>
  public bool HasRunFailed => BuildState == EditorBuildState.RunFailed;

  /// <summary>Gets whether compilation is in progress.</summary>
  public bool IsBuilding => BuildState == EditorBuildState.Building;

  /// <summary>Gets a value indicating whether an operation is currently in progress.</summary>
  public bool IsBusy { get => _isBusy; private set => SetProperty(ref _isBusy, value); }

  /// <summary>Gets whether an update check or installation is in progress.</summary>
  public bool IsCheckingForUpdates { get => _isCheckingForUpdates; private set => SetProperty(ref _isCheckingForUpdates, value); }

  /// <summary>Gets whether the Cool Slate theme is selected.</summary>
  public bool IsCoolSlateTheme => _settings?.Ide.Theme == IdeTheme.CoolSlate;

  /// <summary>Gets whether the dark theme is selected.</summary>
  public bool IsDarkTheme => _settings?.Ide.Theme == IdeTheme.Dark;

  /// <summary>Gets whether the light theme is selected.</summary>
  public bool IsLightTheme => _settings?.Ide.Theme == IdeTheme.Light;

  /// <summary>Gets whether the system theme is selected.</summary>
  public bool IsSystemTheme => (_settings?.Ide.Theme ?? IdeTheme.System) == IdeTheme.System;

  /// <summary>Gets the root of the docking layout.</summary>
  public IRootDock Layout { get; }

  /// <summary>Gets the active start shortcut when it runs the startup project without debugging.</summary>
  public KeyboardShortcut? ProjectRunGesture => RunProjectOnF5 ? Shortcuts["CompileBuildAndRun"] : null;

  /// <summary>Gets active shortcuts for menu hints and keyboard routing in all editor windows.</summary>
  public IReadOnlyDictionary<string, KeyboardShortcut?> Shortcuts { get; private set; }

  /// <summary>Gets the workspace tree and its commands.</summary>
  public SolutionExplorerViewModel SolutionExplorer { get; }

  /// <summary>Gets the current shell status message.</summary>
  public string Status { get => _chordPrompt ?? _status; private set => SetProperty(ref _status, value); }

  /// <summary>Gets the window title including the active document name.</summary>
  public string Title => ActiveDocument is { } document ? $"{document.DisplayTitle} — Zero IDE" : "Zero IDE";

  /// <summary>Shared by this window's controls, key bindings and add-in context.</summary>
  internal IdeCommandService Commands => _commands ??= new(this);

  /// <summary>Gets the event service used to connect the desktop shell to add-in build notifications.</summary>
  internal IIdeEventService? Events => _events;

  /// <summary>Gets the service that persists IDE preferences.</summary>
  internal ISettingsService? SettingsService => _settings;

  /// <summary>Gets the loader for project and solution manifests.</summary>
  internal ProjectWorkspaceLoader Workspaces => _executionCoordinator?.Workspaces ?? AddinHost.Default.Workspaces;

  /// <summary>Gets whether F5 should run the project without debugging.</summary>
  private bool RunProjectOnF5 => (_manifestOpen || TargetBinding is { SupportsDebugging: false }) && !IsDebugging;

  /// <summary>Gets the command currently assigned to the Start action.</summary>
  private DelegateCommand StartCommand => RunProjectOnF5 ? CmdBuildAndRun : CmdDebugContinue;

  /// <summary>Gets the language binding for the current build target.</summary>
  private IProjectBinding? TargetBinding =>
    Workspaces.Bindings.Compiler(_startupProject?.EntryPath ?? ActiveDocument?.File?.TryGetLocalPath() ?? ActiveDocument?.Editor.FileName);

  /// <summary>Makes a text tab the active editor.</summary>
  /// <param name="document">The document affected by the operation.</param>
  public void ActivateDocument(EditorDocument document)
  {
    if (!Documents.Contains(document) ||
        ReferenceEquals(_activeDocument, document))
      return;

    _activeDocument = document;
    _activeReadOnlyDocument = null;
    NotifyActiveDocumentChanged();
  }

  /// <summary>Checks whether pending changes allow the IDE to close.</summary>
  /// <returns>A task returning true if shutdown can continue.</returns>
  public async Task<bool> CanCloseAsync()
  {
    if (_closingForUpdate)
    {
      await EndSessionAsync(CaptureWorkspace());
      DockFactory.ApproveApplicationClose();
      return true;
    }

    // TODO: Inform user that an operation (debugging) is in progress and must be stopped before closing the IDE.
    if (IsBusy)
      return false;

    IsBusy = true;

    try
    {
      var session = CaptureWorkspace();
      if (!await ConfirmSaveAsync())
        return false;

      if (_debugSession is not null)
        await _debugSession.StopAsync();

      await EndSessionAsync(session);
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

  /// <summary>Requests closure of one text tab.</summary>
  /// <param name="document">The document affected by the operation.</param>
  /// <returns>A task returning true if the requested tabs could close.</returns>
  public Task<bool> CloseDocumentAsync(EditorDocument document) => CloseDocumentsAsync([document]);

  /// <summary>Requests closure of the specified text tabs.</summary>
  /// <param name="documents">The editor tabs to close.</param>
  /// <returns>A task returning true if the requested tabs could close.</returns>
  public Task<bool> CloseDocumentsAsync(IReadOnlyList<EditorDocument> documents) => CloseTabsAsync(documents, []);

  /// <summary>Loads a solution or project as a workspace, or opens another file in the editor.</summary>
  /// <param name="path">The local path to the solution, project, or file.</param>
  /// <returns>A task that completes when the open request has been handled.</returns>
  public Task OpenWorkspaceFileAsync(string path) => OpenWorkspaceFileAsync(path, asText: false);

  /// <summary>Activates a read-only tab and clears the active source editor.</summary>
  /// <param name="document">The document affected by the operation.</param>
  internal void ActivateReadOnlyDocument(IDockable document)
  {
    if (ReferenceEquals(_activeReadOnlyDocument, document))
      return;

    _activeDocument = null;
    _activeReadOnlyDocument = document;
    NotifyActiveDocumentChanged();
  }

  /// <summary>Starts one automatic update check when enabled in the saved settings.</summary>
  /// <returns>A task that completes when the startup update check finishes.</returns>
  internal Task CheckForUpdatesOnStartupAsync()
  {
    if (_startupUpdateChecked || _disposed)
      return Task.CompletedTask;

    _startupUpdateChecked = true;

    return _settings?.Ide.CheckForUpdatesOnStartup == true
      ? CheckForUpdatesAsync(checkOnStartup: true)
      : Task.CompletedTask;
  }

  /// <summary>Coordinates closing editor and properties tabs after resolving pending changes.</summary>
  /// <param name="documents">The editor tabs to close.</param>
  /// <param name="properties">The project properties tabs to close.</param>
  /// <returns>A task returning true if the requested tabs could close.</returns>
  internal async Task<bool> CloseTabsAsync(IReadOnlyList<EditorDocument> documents, IReadOnlyList<ProjectPropertiesDocument> properties)
  {
    if (IsBusy || IsDebugging)
      return false;

    IsBusy = true;

    try
    {
      if (!await ConfirmAndCloseDocumentsAsync(documents, properties))
        return false;

      await CheckpointAsync();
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

  /// <summary>Clears a closed read-only tab if another document has yet to take focus.</summary>
  /// <param name="document">The document affected by the operation.</param>
  internal void OnReadOnlyDocumentClosed(IDockable document)
  {
    if (!ReferenceEquals(_activeReadOnlyDocument, document))
      return;

    _activeReadOnlyDocument = null;
    NotifyActiveDocumentChanged();
  }

  /// <summary>Removes the untouched Untitled placeholder when it is the only open document.</summary>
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

  /// <summary>Temporarily shows a pending chord without overwriting the latest shell status.</summary>
  /// <param name="prefix">First keystroke, or null to restore normal status reporting.</param>
  internal void ShowChordPrompt(KeyGesture? prefix)
  {
    _chordPrompt = prefix == null ? null : $"{prefix} pressed. Waiting for the second key… (Esc to cancel)";
    RaisePropertyChanged(nameof(Status));
  }

  /// <summary>Connects project text and change notifications before docking the editor.</summary>
  /// <param name="document">The editor document to initialize and add.</param>
  private void AddDocument(EditorDocument document)
  {
    document.Editor.ReadProjectEntryText = ReadIntelliSenseProjectEntry;
    document.PropertyChanged += OnDocumentChanged;
    document.Editor.PropertyChanged += OnEditorDebugPropertyChanged;

    Documents.Add(document);
    ApplyDiagnostics(document);
    DockFactory.AddDocument(document);
  }

  /// <summary>Builds the selected target and reports progress, output and failures.</summary>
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

      using var cancellation = new System.Threading.CancellationTokenSource();
      var timer = new System.Diagnostics.Stopwatch();
      var pending = new System.Text.StringBuilder();

      /// <summary>Appends a line of text to the <see cref="pending"/> build output buffer.</summary>
      void WriteLine(string line)
      {
        lock (pending)
          pending.AppendLine(line);
      }

      // Reports a build failure to the user and IDE output.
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
      {
        OptionsKey = target.OptionsKey,
        ResolveCompilerPath = CompilerPath,
        BuildContext = new CompilerBuildContext(WriteLine, cancellation.Token),
      };

      using var flush = Avalonia.Threading.DispatcherTimer.Run(() =>
      {
        if (_buildCancellation != cancellation)
          return true;

        lock (pending)
        {
          if (pending.Length != 0)
          {
            BuildOutput += Environment.NewLine + pending.ToString().TrimEnd();
            pending.Clear();
          }
        }

        return true;
      }, TimeSpan.FromMilliseconds(100));

      // Execute the build request and handle progress updates.
      var outcome = await _executionCoordinator!.ExecuteAsync(request, update =>
      {
        if (update.Stage == BuildExecutionStateId.Build)
        {
          timer.Start();

          _buildCancellation = cancellation;
          CmdCancelBuild.RaiseCanExecuteChanged();
          _diagnosticsId = update.ExecutionId;

          SetDiagnostics([]);
          ShowOutput();
          PublishBuildState(EditorBuildState.Building);

          BuildOutput = Status = $"Building {(project is null ? editor!.FileName : Path.GetFileName(project.Path))} ({configuration})";
        }
        else if (update.Stage == BuildExecutionStateId.Built)
        {
          _buildCancellation = null;
          CmdCancelBuild.RaiseCanExecuteChanged();
          timer.Stop();

          if (_events is null)
            DisplayDiagnostics(update.Compilation!);

          PublishBuildState(EditorBuildState.Idle);
          BuildOutput = FormatOutput(update.Compilation!, timer.Elapsed);
          Status = $"Build succeeded: {update.Compilation!.OutputPath}";
        }
        else if (update.Stage == BuildExecutionStateId.Completed && mode == BuildExecutionMode.Run)
        {
          Status = $"Started {update.Compilation!.OutputPath}";
          BuildOutput += Environment.NewLine + Status;
        }
      });

      if (outcome.Stage == BuildExecutionStateId.Canceled && cancellation.IsCancellationRequested)
      {
        PublishBuildState(EditorBuildState.Idle);
        Status = "Build canceled";
        BuildOutput += Environment.NewLine + Status;
      }
      else if (outcome.Stage == BuildExecutionStateId.Failed)
      {
        if (outcome.Error is { } error)
        {
          ReportBuildFailure(error);
        }
        else
        {
          PublishBuildState(EditorBuildState.Failed);
          Status = "Build failed";
          BuildOutput = FormatOutput(outcome.Compilation!, timer.Elapsed);
          if (_events is null)
            DisplayDiagnostics(outcome.Compilation!);
        }
      }
      else if (outcome.Stage == BuildExecutionStateId.RunFailed)
      {
        PublishBuildState(EditorBuildState.RunFailed);
        Status = "Run failed";
        BuildOutput += Environment.NewLine + outcome.Error!.Message;
        await _dialogs.ShowMessageAsync("Run failure", outcome.Error.Message);
      }
    }
    catch (Exception ex)
    {
      ReportBuildFailure(ex);
    }
    finally
    {
      _buildCancellation = null;
      CmdCancelBuild.RaiseCanExecuteChanged();
    }
  }

  /// <summary>Checks for an update and asks before downloading and installing it.</summary>
  /// <param name="checkOnStartup">Whether to check in the background and only prompt when an update is available.</param>
  /// <returns>A task that completes when the update check finishes.</returns>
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

  /// <summary>Cleans output for the active build target.</summary>
  /// <returns>A task that completes when cleaning finishes.</returns>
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
      _diagnosticsId = Guid.Empty;
      SetDiagnostics([]);
      BuildOutput = Status = $"Cleaned {Path.GetFileName(sourcePath)} ({BuildConfiguration})";
    }
    catch (Exception ex)
    {
      ReportBuildFailure(ex);
    }
  }

  /// <summary>Closes the active tab and prompts for any unsaved source changes.</summary>
  /// <returns>A task that completes when the close request is resolved.</returns>
  private async Task CloseActiveDocumentAsync()
  {
    if (_activeReadOnlyDocument is ProjectPropertiesDocument properties)
      await ConfirmAndCloseDocumentsAsync([], [properties]);
    else if (_activeReadOnlyDocument is { } readOnlyDocument)
      DockFactory.RemoveReadOnlyDocument(readOnlyDocument);
    else if (ActiveDocument is { } document && await ConfirmSaveAsync(document))
    {
      RemoveDocument(document);
      await CheckpointAsync();
    }
  }

  /// <summary>Confirms the entire group before removing any tabs so cancellation keeps the group intact.</summary>
  /// <param name="documents">Snapshot of the tabs to close while the caller owns the busy state.</param>
  /// <returns>True when all requested tabs have closed.</returns>
  /// <param name="properties">The project properties tabs to close.</param>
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

  /// <summary>Requests save decisions for modified properties and text tabs.</summary>
  /// <returns>A task returning true if every pending change was resolved.</returns>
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

  /// <summary>Resolves unsaved changes in one editor before closing.</summary>
  /// <param name="document">The document affected by the operation.</param>
  /// <returns>A task returning true if the document can close.</returns>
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
  /// <returns>A command that observes changes to the busy and debugging states.</returns>
  private DelegateCommand CreateCommand(Func<Task> action, Func<bool>? canExecute = null) =>
    new DelegateCommand(
      async () => await ExecuteCommandAsync(action, canExecute),
      () => !IsBusy && !IsDebugging && canExecute?.Invoke() != false)
    .ObservesProperty(() => IsBusy)
    .ObservesProperty(() => IsDebugging);

  /// <summary>Runs an allowed command, manages the busy state and reports failures.</summary>
  /// <remarks>Busy or debugging shells skip the command. Failures always clear the busy state.</remarks>
  /// <param name="action">The asynchronous operation to execute.</param>
  /// <param name="canExecute">An optional additional check before execution.</param>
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

  /// <summary>Refreshes bindings and commands that depend on the selected document.</summary>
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

  /// <summary>Refreshes the checked states of the theme menu entries.</summary>
  private void NotifyThemeChanged()
  {
    RaisePropertyChanged(nameof(IsSystemTheme));
    RaisePropertyChanged(nameof(IsLightTheme));
    RaisePropertyChanged(nameof(IsDarkTheme));
    RaisePropertyChanged(nameof(IsCoolSlateTheme));
  }

  /// <summary>Updates the shell when a document title or modification state changes.</summary>
  /// <param name="sender">The event source.</param>
  /// <param name="e">The property changed event data.</param>
  private void OnDocumentChanged(object? sender, PropertyChangedEventArgs e)
  {
    if (e.PropertyName is nameof(EditorDocument.Title) or nameof(EditorDocument.IsModified))
    {
      RaisePropertyChanged(nameof(Title));

      if (sender is EditorDocument document)
        DockFactory.UpdateWindowTitle(document);
    }
  }

  /// <summary>Refreshes menu hints, window shortcuts and theme selections after applying settings.</summary>
  /// <param name="sender">Settings service publishing the changes.</param>
  /// <param name="args">Settings change notification.</param>
  private void OnSettingsChanged(object? sender, EventArgs args)
  {
    if (_settings == null)
      return;

    Shortcuts = KeyboardShortcuts.Read(_settings.Ide, _settings.Ide.VisualStudioKeyboard);
    RaisePropertyChanged(nameof(Shortcuts));
    RaiseStartGesturesChanged();
    NotifyThemeChanged();
  }

  /// <summary>Prompts for a file to open.</summary>
  /// <returns>A task that completes when file selection and opening finish.</returns>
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

  /// <summary>Opens the selected file in the editor.</summary>
  /// <param name="file">The storage file to open.</param>
  /// <returns>A task that completes when the file has been handled.</returns>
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
    editor.ProjectFormatting = SolutionExplorer.FormattingFor(file.TryGetLocalPath());
    AddDocument(new EditorDocument(editor) { File = file, FileEncoding = encoding, SavedContentsHash = contentsHash });
    Status = $"Opened {file.Name}";
  }

  /// <summary>Prompts for a folder to load as a workspace.</summary>
  /// <returns>A task that completes when the folder selection is handled.</returns>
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

  /// <summary>Removes an editor from the open document collection.</summary>
  /// <param name="document">The document affected by the operation.</param>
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

  /// <summary>Reports an exception raised while building the target.</summary>
  /// <param name="exception">The failure to report.</param>
  private void ReportBuildFailure(Exception exception)
  {
    PublishBuildState(EditorBuildState.Failed);
    Status = "Build failed";
    BuildOutput = exception.Message;

    _diagnosticsId = Guid.Empty;
    SetDiagnostics([new CompilerDiagnostic(DiagnosticSeverity.Error, exception.Message)]);
    ShowErrors();
  }

  /// <summary>Saves pending changes in open documents.</summary>
  /// <returns>A task that completes when the save requests have been processed.</returns>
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

  /// <summary>Writes the document to its destination and updates the saved baseline.</summary>
  /// <param name="document">The document affected by the operation.</param>
  /// <param name="saveAs">Whether to prompt for a new destination.</param>
  /// <returns>A task returning true if the document was saved.</returns>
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
    var loadedProject = properties != null || (Workspaces.IsProject(path) &&
      SolutionExplorer.FindProjectByPath(path) != null);
    var snapshot = loadedProject ? Workspaces.ParseProject(path, text) : default;
    var sameFile = string.Equals(currentPath, path, comparison);
    var contentsHash = await EditorFile.WriteAsync(path, text, document.FileEncoding,
      sameFile ? document.SavedContentsHash : null);

    document.File = file;
    editor.ProjectFormatting = SolutionExplorer.FormattingFor(path);
    document.SavedContentsHash = contentsHash;
    editor.MarkSaved(file.Name, text);
    if (loadedProject)
    {
      properties?.Reload(snapshot.Root, snapshot.Project);
      RefreshSavedProject(path);
    }

    Status = $"Saved {file.Name}";
    if (_sessions != null)
      await SaveCheckpointAsync(null, CaptureRecovery());

    return true;
  }

  /// <summary>Applies the selected theme and persists the preference.</summary>
  /// <param name="theme">The theme to use.</param>
  /// <returns>A task that completes when the theme change finishes.</returns>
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

  /// <summary>Reveals the Solution Explorer tool window.</summary>
  /// <returns>A task that completes when Solution Explorer is shown.</returns>
  private Task ShowSolutionExplorerAsync()
  {
    DockFactory.ShowSolutionExplorer();
    return Task.CompletedTask;
  }
}
