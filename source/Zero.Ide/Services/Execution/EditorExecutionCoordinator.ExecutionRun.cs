// Copyright Xeno Innovations, Inc. 2026
// See the LICENSE file in the project root for more information.

using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Lite.StateMachine;
using Zero.Ide.Events;
using Zero.Ide.Extensibility.Build;
using Zero.Ide.Extensibility.Projects;
using Zero.Ide.Services.Build;
using Zero.Ide.Services.Events;
using Zero.Ide.Services.Projects;

namespace Zero.Ide.Services.Execution;

/// <summary>Executes actions and reports progress for a single build request.</summary>
public sealed partial class EditorExecutionCoordinator
{
  /// <summary>Holds one workflow's mutable results and executes stage actions on its captured synchronization context.</summary>
  /// <param name="request">The workflow's configuration and save/debug-launch callbacks.</param>
  /// <param name="compiler">The compiler service invoked by the build stage.</param>
  /// <param name="runner">The optional service that launches output in run mode.</param>
  /// <param name="report">The callback receiving stage progress and terminal results.</param>
  /// <param name="uiContext">The caller's captured synchronization context, or null to execute without context marshaling.</param>
  /// <param name="events">The optional event publisher used to notify subscribers about this execution.</param>
  /// <param name="bindings">Input formats and compiler capabilities in the current registry.</param>
  private sealed class ExecutionRun(
    EditorExecutionRequest request,
    ICompilerService compiler,
    IProgramRunner? runner,
    Action<EditorExecutionUpdate> report,
    SynchronizationContext? uiContext,
    IIdeEventService? events,
    ProjectBindings bindings)
  {
    private readonly string _configuration = request.Mode == BuildExecutionMode.Debug && request.ProjectOptions == null
      ? BuildConstants.DebugConfiguration : request.Configuration;

    private readonly Guid _executionId = Guid.NewGuid();

    private IProjectBinding? _binding;
    private CompilerResult? _compilation;
    private string _compilerPath = request.CompilerPath;
    private string? _sourcePath;

    /// <summary>Gets or sets the exception captured by a failed stage.</summary>
    public Exception? Error { get; set; }

    /// <summary>Gets the last progress update reported for this execution.</summary>
    public EditorExecutionUpdate Update { get; private set; } = new(BuildExecutionStage.ValidateCompiler);

    /// <summary>Invokes a stage action on the captured synchronization context when marshaling is required.</summary>
    /// <param name="action">The asynchronous stage operation to invoke.</param>
    /// <returns>A task carrying the stage transition result or the action's exception.</returns>
    public Task<Result> InvokeAsync(Func<Task<Result>> action)
    {
      // Lite.StateMachine uses ConfigureAwait(false); UI operations must retain the caller's context.
      if (uiContext is null || ReferenceEquals(SynchronizationContext.Current, uiContext))
        return action();

      var completed = new TaskCompletionSource<Result>(TaskCreationOptions.RunContinuationsAsynchronously);

      uiContext.Post(async _ =>
      {
        try { completed.SetResult(await action()); }
        catch (Exception ex) { completed.SetException(ex); }
      }, null);
      return completed.Task;
    }

    /// <summary>Reports the entered stage, performs its workflow operation, and selects the transition result.</summary>
    /// <param name="stage">The workflow stage whose operation should execute.</param>
    /// <returns>The transition result indicating success, compiler failure, or save cancellation.</returns>
    public async Task<Result> StepAsync(BuildExecutionStage stage)
    {
      // Sent notification of a build execution-state change to the IDE and any subscribers.
      EventNotify(stage);

      switch (stage)
      {
        case BuildExecutionStage.ValidateCompiler:
          ValidatePath();

          if (request.ProjectOptions == null ? !BuildConstants.IsSupportedConfiguration(_configuration) : !BuildConstants.IsValidName(_configuration))
            throw new ArgumentException("Choose a valid build configuration.");

          break;

        case BuildExecutionStage.Save:
          _sourcePath = await request.SaveSourceAsync();
          if (_sourcePath is null)
            return Result.Failure;

          break;

        case BuildExecutionStage.ValidateSource:
          if (!Path.IsPathFullyQualified(_sourcePath!))
            throw new InvalidOperationException("Building requires a saved local file.");

          _binding = bindings.RequireCompiler(_sourcePath!);
          if (request.Mode == BuildExecutionMode.Debug && !_binding.SupportsDebugging)
            throw new InvalidOperationException("This compiler does not support debugging. Use Build or Run.");

          if (_binding.OptionsKey != request.OptionsKey && request.ResolveCompilerPath != null)
          {
            _compilerPath = request.ResolveCompilerPath(_binding);
            ValidatePath();
          }

          break;

        case BuildExecutionStage.Build:
          // Notify of Build Started
          events?.Publish(new BuildStartedEvent(_executionId, _sourcePath!, _configuration, request.Mode, request.CleanFirst));

          try
          {
            _compilation = request.ProjectOptions is { } options
              ? await compiler.BuildAsync(_compilerPath, _sourcePath!, _configuration, request.CleanFirst,
                request.Mode == BuildExecutionMode.Debug ? options with { DebugSymbols = true } : options)
              : await compiler.BuildAsync(_compilerPath, _sourcePath!, _configuration, request.CleanFirst);
          }
          catch (Exception ex)
          {
            // Notify of a build failure
            events?.Publish(new BuildCompletedEvent(_executionId, _sourcePath!, _configuration, request.Mode, request.CleanFirst, null, ex.Message));
            throw;
          }

          events?.Publish(new BuildCompletedEvent(_executionId, _sourcePath!, _configuration, request.Mode, request.CleanFirst, _compilation, null));
          if (!_compilation.Succeeded)
            return Result.Error;

          EventNotify(BuildExecutionStage.Built);
          break;

        case BuildExecutionStage.Launch:
          if (request.Mode == BuildExecutionMode.Debug)
            await (request.StartDebuggerAsync
              ?? throw new InvalidOperationException("The debugger is unavailable."))(_compilation!.OutputPath, _sourcePath!);
          else if (request.ProjectOptions is { } launch && (launch.Arguments.Length != 0 || launch.WorkingDirectory != null || launch.EnvironmentVariables.Count > 0))
          {
            var installer = _binding!.RunsInstaller;
            var directory = launch.WorkingDirectory ?? Path.GetDirectoryName(installer ? _compilation!.OutputPath : _sourcePath!)!;
            (runner ?? throw new InvalidOperationException("The program runner is unavailable.")).RunConfigured(_compilation!.OutputPath, directory, installer, launch);
          }
          else if (_binding!.RunsInstaller)
            (runner ?? throw new InvalidOperationException("The installer runner is unavailable.")).RunInstaller(
              _compilation!.OutputPath, Path.GetDirectoryName(_compilation.OutputPath)!);
          else
            (runner ?? throw new InvalidOperationException("The program runner is unavailable.")).Run(_compilation!.OutputPath, Path.GetDirectoryName(_sourcePath)!);
          break;
      }

      return Result.Success;
    }

    /// <summary>Reports progress to the caller and publishes the same stage with its execution ID.</summary>
    /// <param name="stage">The entered stage or progress notification to report to the UI and subscribers.</param>
    private void EventNotify(BuildExecutionStage stage)
    {
      Update = new EditorExecutionUpdate(stage, _compilation, Error);
      report(Update);

      // Inform system of a build execution-state change
      events?.Publish(new ExecutionStateChangedEvent(_executionId, request.Mode, _configuration, stage, _sourcePath, Error?.Message));
    }

    /// <summary>Checks the configured path before invoking a compiler.</summary>
    private void ValidatePath()
    {
      if (string.IsNullOrWhiteSpace(_compilerPath))
        throw new InvalidOperationException("Select the compiler path in Tools > Options > Languages before building.");
    }
  }
}
