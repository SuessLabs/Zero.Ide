// Copyright Xeno Innovations, Inc. 2026
// See the LICENSE file in the project root for more information.

using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Threading.Tasks;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using Prism.Commands;
using Zero.Dbg;
using Zero.Dbg.WinPe;
using Zero.Ide.Events;
using Zero.Ide.ViewModels.Debugging;
using Zero.Ide.ViewModels.Editor;

namespace Zero.Ide.ViewModels;

/// <summary>Coordinates debugger commands and source locations.</summary>
public partial class MainWindowViewModel
{
  private readonly IDisposable? _debugStateSubscription;

  private DebugMap? _debugMap;
  private IDebugSession? _debugSession;
  private DebugSnapshot _debugSnapshot = new(DebugState.Idle, "Ready");
  private string? _debugToolbarStatus;
  private bool _disposed;

  /// <summary>Gets the command that starts or resumes debugging.</summary>
  public DelegateCommand CmdDebugContinue { get; private set; } = null!;

  /// <summary>Gets the command that starts, pauses or resumes the debugger.</summary>
  public DelegateCommand CmdDebugPlayPause { get; private set; } = null!;

  /// <summary>Gets the command that steps over the current instruction.</summary>
  public DelegateCommand CmdDebugStepOver { get; private set; } = null!;

  /// <summary>Gets the command that ends the debug session.</summary>
  public DelegateCommand CmdDebugStop { get; private set; } = null!;

  /// <summary>Gets the command that toggles a breakpoint at the caret.</summary>
  public DelegateCommand CmdToggleBreakpoint { get; private set; } = null!;

  /// <summary>Gets the state displayed in the debugger pane.</summary>
  public DebuggerViewModel Debugger { get; } = new();

  /// <summary>Gets the toolbar glyph for the current debug action.</summary>
  public Geometry DebugPlayIcon => Geometry.Parse(IsDebugRunning
    ? "M6,3 L10,3 10,21 6,21 Z M14,3 L18,3 18,21 14,21 Z"
    : "M7,3 L21,12 7,21 Z");

  /// <summary>Gets the caption for the current debug action.</summary>
  public string DebugPlayLabel => IsDebugRunning ? "Pause debugging" :
    IsDebugging
    ? "Continue debugging (F5)"
    : (RunProjectOnF5
      ? "Start debugging"
      : "Start debugging (F5)");

  /// <summary>Gets whether a debug session is starting, running or paused.</summary>
  public bool IsDebugging => _debugSnapshot.State is DebugState.Starting or DebugState.Running or DebugState.Paused;

  /// <summary>Gets whether the target is executing under the debugger.</summary>
  public bool IsDebugRunning => _debugSnapshot.State == DebugState.Running;

  /// <summary>Detaches the shell's event-bus and debugger notifications when its window closes.</summary>
  public void Dispose()
  {
    if (_disposed)
      return;

    _disposed = true;
    _debugStateSubscription?.Dispose();
    _buildStatusSubscription?.Dispose();
    _programStateSubscription?.Dispose();
    _debugSession?.Changed -= OnDebuggerChangedAsync;
  }

  /// <summary>Compares two paths for source file identity.</summary>
  /// <param name="left">The first source path.</param>
  /// <param name="right">The second source path.</param>
  /// <returns>True if the paths identify the same source file.</returns>
  private static bool SameSource(string left, string right) =>
      string.Equals(Path.GetFullPath(left), Path.GetFullPath(right), OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal);

  /// <summary>Maps executable source lines to the editor breakpoint margin.</summary>
  /// <param name="editor">The editor whose document state is used.</param>
  /// <param name="path">The path to inspect.</param>
  private void BindExecutableLines(EditorViewModel editor, string? path)
  {
    var lines = new HashSet<int>();
    if (_debugMap is not null && path is not null)
    {
      foreach (var instruction in _debugMap.Instructions)
        if (SameSource(instruction.FilePath, path)) lines.Add(instruction.Line);
    }

    editor.SetExecutableLines(lines);
  }

  /// <summary>Collects source breakpoints from open editors.</summary>
  /// <returns>The breakpoints to send to the debugger.</returns>
  private List<SourceBreakpoint> CollectBreakpoints()
  {
    var result = new List<SourceBreakpoint>();
    foreach (var document in Documents)
    {
      var path = document.File?.TryGetLocalPath();
      if (path is null)
        continue;

      foreach (var anchor in document.Editor.Breakpoints)

        if (!anchor.IsDeleted)
          result.Add(new SourceBreakpoint(path, anchor.Line));
    }

    return result;
  }

  /// <summary>Creates a debugger command with a state-dependent availability check.</summary>
  /// <param name="action">The asynchronous debugger operation.</param>
  /// <param name="canExecute">The predicate that determines command availability.</param>
  /// <returns>A command that observes the supplied execution predicate.</returns>
  private DelegateCommand DebugCommand(Func<Task> action, Func<bool> canExecute) => new DelegateCommand(
    async () =>
    {
      if (IsBusy || !canExecute())
        return;

      IsBusy = true;
      try
      {
        await action();
      }
      catch (Exception ex)
      {
        Status = $"Debugger: {ex.Message}";
        await _dialogs.ShowMessageAsync("Debugger", ex.Message);
      }
      finally
      {
        IsBusy = false;
      }
    },
    () => !IsBusy && canExecute())
    .ObservesProperty(() => IsBusy)
    .ObservesProperty(() => IsDebugging);

  /// <summary>Starts a debugging session or resumes a paused target.</summary>
  /// <returns>A task that completes when the debugger handles the start or resume request.</returns>
  private async Task DebugContinueAsync()
  {
    if (_debugSnapshot.State == DebugState.Paused)
      _debugSession!.Continue();
    else
    {
      if (!WinPeDebugSession.IsSupported)
        throw new PlatformNotSupportedException("Debugging currently supports Windows x86 programs on a Windows x64 host.");

      await BuildAsync(false, debugAfterBuild: true);
    }
  }

  /// <summary>Looks up an open editor by source path.</summary>
  /// <param name="path">The path to inspect.</param>
  /// <returns>The matching editor tab, or null if the source is not open.</returns>
  private Docking.EditorDocument? FindSourceDocument(string path)
  {
    foreach (var document in Documents)
      if (document.File?.TryGetLocalPath() is { } open && SameSource(open, path))
        return document;

    return null;
  }

  /// <summary>Connects the debug session and initializes its commands.</summary>
  /// <param name="session">The debugger session to connect.</param>
  private void InitializeDebugger(IDebugSession? session)
  {
    _debugSession = session;

    session?.Changed += OnDebuggerChangedAsync;

    CmdDebugContinue = DebugCommand(DebugContinueAsync,
      () => _debugSession is not null &&
            HasBuildTarget && TargetBinding is not { SupportsDebugging: false } &&
            !IsDebugRunning &&
            _debugSnapshot.State != DebugState.Starting)
      .ObservesProperty(() => HasBuildTarget);

    CmdDebugPlayPause = DebugCommand(
      async () =>
      {
        if (IsDebugRunning)
          _debugSession!.Pause();
        else
          await DebugContinueAsync();
      },
      () => _debugSession is not null &&
            HasBuildTarget && TargetBinding is not { SupportsDebugging: false } &&
            _debugSnapshot.State != DebugState.Starting)
      .ObservesProperty(() => HasBuildTarget);

    CmdDebugStepOver = DebugCommand(
      () =>
      {
        _debugSession!.StepOver();
        return Task.CompletedTask;
      },
      () => _debugSnapshot.State == DebugState.Paused
        && !_debugSnapshot.Reason.StartsWith("Unhandled exception", StringComparison.Ordinal));

    CmdDebugStop = DebugCommand(
      async () => await _debugSession!.StopAsync(),
      () => IsDebugging);

    CmdToggleBreakpoint = new DelegateCommand(
      () => Editor.ToggleBreakpoint(Editor.CaretLine),
      () => HasActiveDocument)
      .ObservesProperty(() => HasActiveDocument);
  }

  /// <summary>Starts the debugger with the executable and source mapping.</summary>
  /// <param name="executable">The compiled program to debug.</param>
  /// <param name="sourcePath">The source file for the program.</param>
  /// <returns>A task that completes when the debug launch request finishes.</returns>
  private async Task LaunchDebuggerAsync(string executable, string sourcePath)
  {
    var mapPath = executable + DebugMap.Extension;
    if (!File.Exists(mapPath))
      throw new InvalidOperationException(
        "The compiler did not produce debug information. Rebuild/update the Zero CLI selected in Tools > Options > Languages > Zero Compiler; it must support --debug.");

    _debugMap = DebugMap.Load(mapPath);

    if (_debugMap.Target != "windows-x86")
      throw new NotSupportedException("The Windows PE debugger supports windows-x86. Linux debugging is not implemented yet.");

    foreach (var document in Documents)
    {
      if (document.Editor.IsModified)
        throw new InvalidOperationException($"Save {document.Editor.FileName} before debugging so source lines match the executable.");

      BindExecutableLines(document.Editor, document.File?.TryGetLocalPath());
    }

    foreach (var document in Documents)
      document.Editor.IsDebugReadOnly = true;

    try
    {
      await _debugSession!.LaunchAsync(
        new DebugLaunchOptions(
          executable,
          Path.GetDirectoryName(sourcePath)!,
          _debugMap,
          CollectBreakpoints()));
    }
    catch
    {
      foreach (var document in Documents)
        document.Editor.IsDebugReadOnly = false;

      throw;
    }
  }

  /// <summary>Synchronizes the editor and debugger pane with a session update.</summary>
  /// <param name="sender">The event source.</param>
  /// <param name="snapshot">The latest debugger state.</param>
  private async void OnDebuggerChangedAsync(object? sender, DebugSnapshot snapshot)
  {
    _debugSnapshot = snapshot;

    Debugger.Update(snapshot);
    DockFactory.SetDebuggerVisible(IsDebugging);
    Status = $"Debugger: {snapshot.Reason}";

    RaisePropertyChanged(nameof(IsDebugging));
    RaisePropertyChanged(nameof(IsDebugRunning));
    RaiseStartGesturesChanged();
    RaisePropertyChanged(nameof(DebugPlayIcon));

    CmdDebugContinue.RaiseCanExecuteChanged();
    CmdDebugPlayPause.RaiseCanExecuteChanged();
    CmdDebugStepOver.RaiseCanExecuteChanged();
    CmdDebugStop.RaiseCanExecuteChanged();

    foreach (var document in Documents)
    {
      document.Editor.IsDebugReadOnly = IsDebugging;
      document.Editor.ExecutionLine = 0;
    }

    _events?.Publish(new DebugStateChangedEvent(snapshot.State, snapshot.Reason));

    if (snapshot.State == DebugState.Paused)
    {
      _events?.Publish(new DebugStoppedEvent(
        snapshot.ThreadId,
        snapshot.InstructionPointer,
        snapshot.Reason,
        snapshot.Location?.FilePath,
        snapshot.Location?.Line,
        new List<RegisterValue>(snapshot.Registers ?? []
        ).AsReadOnly()));
    }
    else if (snapshot.State is DebugState.Exited or DebugState.Faulted)
    {
      _events?.Publish(new DebugSessionEndedEvent(
        snapshot.State,
        snapshot.Reason,
        snapshot.ExitCode));
    }

    if (snapshot.State != DebugState.Paused || snapshot.Location is not { } location)
      return;

    try
    {
      var sourceDocument = FindSourceDocument(location.FilePath);
      if (sourceDocument is null)
      {
        var file = await _dialogs.GetLocalFileAsync(location.FilePath);

        if (file is null || !ReferenceEquals(_debugSnapshot, snapshot))
          return;

        await OpenDocumentAsync(file);
        sourceDocument = FindSourceDocument(location.FilePath);
      }

      if (sourceDocument is null || !ReferenceEquals(_debugSnapshot, snapshot))
        return;

      BindExecutableLines(sourceDocument.Editor, location.FilePath);
      sourceDocument.Editor.IsDebugReadOnly = true;

      DockFactory.Activate(sourceDocument);
      sourceDocument.Editor.ExecutionLine = location.Line;
    }
    catch (Exception ex)
    {
      Debugger.Update(snapshot with { Reason = $"{snapshot.Reason}. Cannot display source: {ex.Message}" });
    }
  }

  /// <summary>Consumes Lite.EventIPC debugger transitions and updates running, paused, breakpoint, or normal build status on the UI dispatcher.</summary>
  /// <param name="notification">The current debugger state and transition reason delivered through the IDE's Lite.EventIPC service.</param>
  /// <returns>A task that completes after the UI update or after an irrelevant or stale notification is ignored.</returns>
  private async Task OnDebugStateChangedEventAsync(DebugStateChangedEvent notification)
  {
    await Dispatcher.UIThread.InvokeAsync(() =>
    {
      if (_disposed ||
          _debugSnapshot.State != notification.State ||
          !string.Equals(_debugSnapshot.Reason, notification.Reason, StringComparison.Ordinal))
        return;

      string? status = notification.State switch
      {
        DebugState.Running => "Running...",
        DebugState.Paused when notification.Reason == DebugStopReasons.Breakpoint => "Paused: (Breakpoint)",
        DebugState.Paused => "Paused",
        _ => null,
      };

      SetProperty(ref _debugToolbarStatus, status, nameof(BuildStatus));
    });
  }

  /// <summary>Reevaluates debugger state when editor properties change.</summary>
  /// <param name="sender">The event source.</param>
  /// <param name="e">The property changed event data.</param>
  private void OnEditorDebugPropertyChanged(object? sender, PropertyChangedEventArgs e)
  {
    if (e.PropertyName == nameof(EditorViewModel.BreakpointRevision) && IsDebugging)
      _debugSession?.SetBreakpoints(CollectBreakpoints());
  }
}
