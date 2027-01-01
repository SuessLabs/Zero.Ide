// Copyright Xeno Innovations, Inc. 2026
// See the LICENSE file in the project root for more information.

using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Lite.StateMachine;
using Zero.Ide.Addins;
using Zero.Ide.Services.Build;
using Zero.Ide.Services.Events;
using Zero.Ide.Services.Workspace;

namespace Zero.Ide.Services.Execution;

/// <summary>Builds and runs the state machine for each execution mode and exports the same transitions for documentation.</summary>
/// <param name="compiler">The service that compiles saved source files and optionally cleans existing output.</param>
/// <param name="runner">The service used to launch output without debugging; required only for run mode.</param>
/// <param name="events">The optional service that publishes observational execution and compiler notifications.</param>
public sealed partial class EditorExecutionCoordinator(
  ICompilerService compiler,
  IProgramRunner? runner = null,
  IIdeEventService? events = null)
{
  private int _executing;

  /// <summary>Gets the workspace loader used to resolve compiler bindings for this workflow.</summary>
  internal ProjectWorkspaceLoader Workspaces => (compiler as CompilerService)?.Workspaces ?? AddinHost.Default.Workspaces;

  /// <summary>Exports the registered workflow for the requested mode as Graphviz DOT without executing any states.</summary>
  /// <param name="mode">The build, run, or debug workflow whose transitions should be exported.</param>
  /// <returns>The Graphviz DOT representation of the selected workflow.</returns>
  /// <exception cref="ArgumentOutOfRangeException">The mode has no registered workflow.</exception>
  public static string ExportStateDiagram(BuildExecutionMode mode) =>
    CreateMachine(mode).ExportUml(
      initialStateIds: [BuildExecutionStateId.ValidateCompiler],
      includeLegend: false,
      transitionColors: new Dictionary<Result, string>
      {
        [Result.Success] = "#2563EB",
        [Result.Error] = "#B91C1C",
        [Result.Failure] = "#B45309",
      },
      graphName: $"Zero IDE — {mode}",
      rankLeftToRight: false,
      nodeLabelSelector: stage => stage switch
      {
        BuildExecutionStateId.ValidateCompiler => $"1. {nameof(ValidateCompilerState)}",
        BuildExecutionStateId.Save => $"2. {nameof(SaveSourceState)}",
        BuildExecutionStateId.ValidateSource => $"3. {nameof(ValidateSourceState)}",
        BuildExecutionStateId.Build => $"4. {nameof(CompileState)}",
        BuildExecutionStateId.Launch => $"5. {nameof(LaunchState)}",
        BuildExecutionStateId.Completed => $"6. {nameof(CompletedState)}",
        BuildExecutionStateId.Canceled => $"2a/4a. {nameof(CanceledState)}",
        BuildExecutionStateId.Failed => nameof(FailedState),
        BuildExecutionStateId.RunFailed => $"5a. {nameof(RunFailedState)}",
        _ => stage.ToString(),
      });

  /// <summary>Executes one workflow at a time, reporting progress on the caller's captured synchronization context.</summary>
  /// <param name="request">The configuration and callbacks for saving, compiling, and optionally launching the active document.</param>
  /// <param name="report">The progress callback invoked as stages are entered; terminal updates include available results and errors.</param>
  /// <returns>The terminal workflow update, distinguishing completion, cancellation, build failure, and run failure.</returns>
  /// <exception cref="InvalidOperationException">Another execution is already in progress.</exception>
  public async Task<EditorExecutionUpdate> ExecuteAsync(EditorExecutionRequest request, Action<EditorExecutionUpdate> report)
  {
    if (Interlocked.CompareExchange(ref _executing, 1, 0) != 0)
      throw new InvalidOperationException("An editor execution is already in progress.");

    try
    {
      var run = new ExecutionRun(request, compiler, runner, report, SynchronizationContext.Current, events, Workspaces.Bindings);

      // Build state instances for each execution stage.
      var states = new Dictionary<Type, IState<BuildExecutionStateId>>
      {
        [typeof(ValidateCompilerState)] = new ValidateCompilerState(run),
        [typeof(SaveSourceState)] = new SaveSourceState(run),
        [typeof(ValidateSourceState)] = new ValidateSourceState(run),
        [typeof(CompileState)] = new CompileState(run),
        [typeof(LaunchState)] = new LaunchState(run),
        [typeof(CompletedState)] = new CompletedState(run),
        [typeof(CanceledState)] = new CanceledState(run),
        [typeof(FailedState)] = new FailedState(run),
        [typeof(RunFailedState)] = new RunFailedState(run),
      };

      var machine = CreateMachine(request.Mode, type => states[type]);

      await machine.RunAsync(BuildExecutionStateId.ValidateCompiler);
      return run.Update;
    }
    finally
    {
      Volatile.Write(ref _executing, 0);
    }
  }

  /// <summary>Shares one transition definition between execution and diagram export, omitting states unused by the selected mode.</summary>
  /// <param name="mode">The workflow mode that determines launch states and failure transitions.</param>
  /// <param name="factory">The optional state-instance resolver used during execution; omitted when exporting transitions only.</param>
  /// <returns>A state machine configured with the selected workflow's transitions.</returns>
  private static StateMachine<BuildExecutionStateId> CreateMachine(BuildExecutionMode mode, Func<Type, object?>? factory = null)
  {
    if (mode is not (BuildExecutionMode.Build or BuildExecutionMode.Run or BuildExecutionMode.Debug))
      throw new ArgumentOutOfRangeException(nameof(mode));

    var machine = new StateMachine<BuildExecutionStateId>(containerFactory: factory)
      .RegisterState<ValidateCompilerState>(BuildExecutionStateId.ValidateCompiler, BuildExecutionStateId.Save, BuildExecutionStateId.Failed)
      .RegisterState<SaveSourceState>(BuildExecutionStateId.Save, BuildExecutionStateId.ValidateSource, BuildExecutionStateId.Failed, BuildExecutionStateId.Canceled, parentStateId: null)
      .RegisterState<ValidateSourceState>(BuildExecutionStateId.ValidateSource, BuildExecutionStateId.Build, BuildExecutionStateId.Failed)
      .RegisterState<CompileState>(BuildExecutionStateId.Build,
        mode == BuildExecutionMode.Build ? BuildExecutionStateId.Completed : BuildExecutionStateId.Launch,
        BuildExecutionStateId.Failed, BuildExecutionStateId.Canceled, parentStateId: null)
      .RegisterState<CompletedState>(BuildExecutionStateId.Completed)
      .RegisterState<CanceledState>(BuildExecutionStateId.Canceled)
      .RegisterState<FailedState>(BuildExecutionStateId.Failed);

    if (mode != BuildExecutionMode.Build)
    {
      machine.RegisterState<LaunchState>(
        stateId: BuildExecutionStateId.Launch,
        onSuccess: BuildExecutionStateId.Completed,
        onError: (mode == BuildExecutionMode.Run) ? BuildExecutionStateId.RunFailed : BuildExecutionStateId.Failed);
    }

    if (mode == BuildExecutionMode.Run)
      machine.RegisterState<RunFailedState>(BuildExecutionStateId.RunFailed);

    return machine;
  }
}
