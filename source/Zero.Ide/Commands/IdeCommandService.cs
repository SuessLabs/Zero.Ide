// Copyright Xeno Innovations, Inc. 2026
// See the LICENSE file in the project root for more information.

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Windows.Input;
using Avalonia.Threading;
using Prism.Commands;
using Zero.Ide.Addins;
using Zero.Ide.Extensibility;
using Zero.Ide.Extensibility.Commands;
using Zero.Ide.ViewModels;

namespace Zero.Ide.Commands;

/// <summary>Shares the shell's existing command instances with add-ins in this window.</summary>
/// <param name="shell">The window view model that supplies the built-in commands.</param>
/// <remarks>Register, look up, and execute commands on the UI thread.</remarks>
internal sealed class IdeCommandService(MainWindowViewModel shell) : IIdeCommandService
{
  /// <summary>Maps IDE command identifiers to their corresponding <see cref="ICommand"/> handlers.</summary>
  /// <remarks>
  ///   Uses <see cref="StringComparer.Ordinal"/> for case-sensitive key comparison and is initialized
  ///   with the shell's built-in command bindings.
  /// </remarks>
  private readonly Dictionary<string, ICommand> _commands = new(StringComparer.Ordinal)
  {
    [IdeCommandId.FileNew] = shell.CmdNew,
    [IdeCommandId.FileNewProject] = shell.CmdNewProject,
    [IdeCommandId.FileOpen] = shell.CmdOpen,
    [IdeCommandId.FileOpenFolder] = shell.CmdOpenFolder,
    [IdeCommandId.FileSave] = shell.CmdSave,
    [IdeCommandId.FileSaveAs] = shell.CmdSaveAs,
    [IdeCommandId.FileSaveAll] = shell.CmdSaveAll,
    [IdeCommandId.FileCloseDocument] = shell.CmdCloseDocument,
    [IdeCommandId.FileCloseFolder] = shell.CmdCloseFolder,
    [IdeCommandId.FileCloseSolution] = shell.CmdCloseSolution,
    [IdeCommandId.FileSaveFolderAsSolution] = shell.CmdSaveFolderAsSolution,
    [IdeCommandId.FileSaveSelectedManifest] = shell.CmdSaveSelectedManifest,
    [IdeCommandId.FileSaveSolutionAs] = shell.CmdSaveSolutionAs,
    [IdeCommandId.FileExit] = shell.CmdExit,
    [IdeCommandId.ViewBuildOutput] = shell.CmdBuildOutput,
    [IdeCommandId.ViewShowBottomPanel] = new DelegateCommand<Tuple<string, string, Func<Avalonia.Controls.Control>>>(
      request => shell.DockFactory.ShowBottomPanel(request.Item1, request.Item2, request.Item3),
      request => request != null),
    [IdeCommandId.WorkspaceGetSolution] = new DelegateCommand<Action<string?, Func<IEnumerable<string>>>>(
      receive => shell.SolutionExplorer.GetSolution(receive), receive => receive != null),
    [IdeCommandId.ViewShowSolutionExplorer] = shell.CmdShowSolutionExplorer,
    [IdeCommandId.Build] = shell.CmdBuild,
    [IdeCommandId.BuildRebuild] = shell.CmdRebuild,
    [IdeCommandId.BuildClean] = shell.CmdClean,
    [IdeCommandId.BuildAndRun] = shell.CmdBuildAndRun,
    [IdeCommandId.DebugStart] = shell.CmdStart,
    [IdeCommandId.DebugContinue] = shell.CmdDebugContinue,
    [IdeCommandId.DebugPlayPause] = shell.CmdDebugPlayPause,
    [IdeCommandId.DebugStepOver] = shell.CmdDebugStepOver,
    [IdeCommandId.DebugStop] = shell.CmdDebugStop,
    [IdeCommandId.DebugToggleBreakpoint] = shell.CmdToggleBreakpoint,
    [IdeCommandId.ToolsOptions] = shell.CmdOptions,
    [IdeCommandId.ToolsThemeCoolSlate] = shell.CmdThemeCoolSlate,
    [IdeCommandId.ToolsThemeDark] = shell.CmdThemeDark,
    [IdeCommandId.ToolsThemeLight] = shell.CmdThemeLight,
    [IdeCommandId.ToolsThemeSystem] = shell.CmdThemeSystem,
    [IdeCommandId.HelpAbout] = shell.CmdAbout,
    [IdeCommandId.HelpCheckForUpdates] = shell.CmdCheckForUpdates,
  };

  /// <summary>Checks whether a command can run with the supplied parameter.</summary>
  /// <param name="id">The case-sensitive command identifier.</param>
  /// <param name="parameter">The value passed to the command's availability check.</param>
  /// <returns><see langword="true"/> if the command is registered and enabled for this parameter.</returns>
  public bool CanExecute(string id, object? parameter = null) => Find(id)?.CanExecute(parameter) == true;

  /// <summary>Dispatches a command if it is currently enabled.</summary>
  /// <param name="id">The case-sensitive command identifier.</param>
  /// <param name="parameter">The value used for both the availability check and execution.</param>
  /// <returns><see langword="false"/> if the command is missing or disabled, otherwise <see langword="true"/>.</returns>
  /// <remarks>A successful dispatch does not guarantee that asynchronous work has completed.</remarks>
  public bool Execute(string id, object? parameter = null)
  {
    if (Find(id) is not { } command || !command.CanExecute(parameter))
      return false;

    command.Execute(parameter);
    return true;
  }

  /// <summary>Looks up the shared command instance for use in UI bindings.</summary>
  /// <param name="id">The case-sensitive command identifier.</param>
  /// <returns>The registered command, even if disabled, or <see langword="null"/> if the ID is unknown.</returns>
  public ICommand? Find(string id)
  {
    Dispatcher.UIThread.VerifyAccess();
    return _commands.GetValueOrDefault(id);
  }

  /// <summary>Registers an add-in command under its manifest ID.</summary>
  /// <param name="contribution">The command metadata and activation callback discovered by the host.</param>
  /// <param name="context">The window's extension context passed to the add-in on each execution.</param>
  /// <returns>The new command, or <see langword="null"/> if the ID is already registered.</returns>
  /// <remarks>
  ///   <see cref="AddinHost"/> activates the add-in command on first execution.
  ///   The wrapper logs exceptions thrown by the add-in callback.
  /// </remarks>
  internal ICommand? Register(AddinCommand contribution, IIdeExtensionContext context)
  {
    var command = new DelegateCommand(() =>
    {
      try { contribution.Execute(context); }
      catch (Exception ex) { Trace.TraceError(ex.ToString()); }
    });

    if (_commands.TryAdd(contribution.Id, command))
      return command;

    Trace.TraceWarning($"Ignoring duplicate IDE command '{contribution.Id}'.");
    return null;
  }
}
