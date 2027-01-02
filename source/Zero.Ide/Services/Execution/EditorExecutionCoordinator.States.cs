// Copyright Xeno Innovations, Inc. 2026
// See the LICENSE file in the project root for more information.

using System;
using System.Threading.Tasks;
using Lite.StateMachine;

namespace Zero.Ide.Services.Execution;

/// <summary>Defines the individual workflow states and selects the next transition after each step succeeds, fails or is canceled.</summary>
public sealed partial class EditorExecutionCoordinator
{
  /// <summary>2a/4a. Reports a canceled save or compilation and prevents launch.</summary>
  /// <param name="run">The current workflow's saved source, results, callbacks, and notification context.</param>
  private sealed class CanceledState(ExecutionRun run) : ExecutionState(run);

  /// <summary>4. Invokes the compiler with the selected configuration and clean option, retaining diagnostics and checking success before launch.</summary>
  /// <param name="run">The current workflow's compiler request, results, and notification context.</param>
  private sealed class CompileState(ExecutionRun run) : ExecutionState(run);

  /// <summary>6. Reports successful completion after launch, or directly after step 4 for a build-only request.</summary>
  /// <param name="run">The current workflow's completed results and notification context.</param>
  private sealed class CompletedState(ExecutionRun run) : ExecutionState(run);

  /// <summary>Shared base for steps 1–6 and alternate exits; runs state actions on the caller's UI context and routes exceptions to error transitions.</summary>
  /// <param name="run">The current workflow's stage executor, results, and captured synchronization context.</param>
  private abstract class ExecutionState(ExecutionRun run) : IState<BuildExecutionStateId>
  {
    /// <summary>Executes the entered stage and selects its next transition, capturing exceptions as workflow errors.</summary>
    /// <param name="context">The state-machine context identifying the entered stage and accepting the next transition result.</param>
    /// <returns>A task that completes when the stage action and transition selection finish.</returns>
    public async Task OnEnter(Context<BuildExecutionStateId> context)
    {
      try
      {
        context.NextState(await run.InvokeAsync(() => run.StepAsync(context.CurrentStateId)));
      }
      catch (Exception ex)
      {
        run.Error = ex;
        context.NextState(Result.Error);
      }
    }

    /// <summary>Completes the pre-entry hook without additional work.</summary>
    /// <param name="context">The state-machine context for the stage about to be entered.</param>
    /// <returns>An already completed task.</returns>
    public Task OnEntering(Context<BuildExecutionStateId> context) => Task.CompletedTask;

    /// <summary>Completes the exit hook without additional work.</summary>
    /// <param name="context">The state-machine context for the stage being exited.</param>
    /// <returns>An already completed task.</returns>
    public Task OnExit(Context<BuildExecutionStateId> context) => Task.CompletedTask;
  }

  /// <summary>1–5, alternate terminal path. Reports validation, save, compilation, or debugger-startup failure instead of continuing to subsequent steps.</summary>
  /// <param name="run">The current workflow's error, compilation results, and notification context.</param>
  private sealed class FailedState(ExecutionRun run) : ExecutionState(run);

  /// <summary>5. After successful compilation, launches the executable normally or starts a debug session; skipped for build-only requests.</summary>
  /// <param name="run">The current workflow's compiled output, launch services, and mode.</param>
  private sealed class LaunchState(ExecutionRun run) : ExecutionState(run);

  /// <summary>5a. Alternate terminal path: reports a normal program-launch failure while preserving successful compiler output.</summary>
  /// <param name="run">The current workflow's launch error, successful compilation result, and notification context.</param>
  private sealed class RunFailedState(ExecutionRun run) : ExecutionState(run);

  /// <summary>2. Runs the source-saving callback and captures its resulting path; cancellation branches to step 2a.</summary>
  /// <param name="run">The current workflow's save callback, source path, and notification context.</param>
  private sealed class SaveSourceState(ExecutionRun run) : ExecutionState(run);

  /// <summary>1. Checks the compiler and effective build configuration before requesting a save.</summary>
  /// <param name="run">The current workflow's compiler settings, effective configuration, and notification context.</param>
  private sealed class ValidateCompilerState(ExecutionRun run) : ExecutionState(run);

  /// <summary>3. Checks the local source path, compiler binding and debugging support.</summary>
  /// <param name="run">The current workflow's saved source path and notification context.</param>
  private sealed class ValidateSourceState(ExecutionRun run) : ExecutionState(run);
}
