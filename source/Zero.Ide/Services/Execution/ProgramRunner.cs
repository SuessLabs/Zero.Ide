// Copyright Xeno Innovations, Inc. 2026
// See the LICENSE file in the project root for more information.

using System;
using System.Diagnostics;
using System.IO;
using System.Threading.Tasks;
using Zero.Compilation;
using Zero.Ide.Events;
using Zero.Ide.Extensibility.Build;
using Zero.Ide.Services.Events;

namespace Zero.Ide.Services.Execution;

/// <summary>Launches compatible executables and publishes their lifecycle while keeping the editor responsive.</summary>
/// <param name="events">The optional Lite.EventIPC service used to signal application start, completion, and monitoring failure.</param>
public sealed class ProgramRunner(IIdeEventService? events = null) : IProgramRunner
{
  /// <summary>Starts an application directly and observes its exit asynchronously without blocking the caller.</summary>
  /// <param name="executablePath">The compiled executable whose target must be compatible with the current host.</param>
  /// <param name="workingDirectory">The working directory assigned to the launched application.</param>
  public void Run(string executablePath, string workingDirectory)
    => RunConfigured(executablePath, workingDirectory, false, null);

  /// <inheritdoc />
  public void RunConfigured(string executablePath, string workingDirectory, bool installer, ProjectBuildOptions? options)
  {
    if (installer)
    {
      if (!OperatingSystem.IsWindows())
        throw new PlatformNotSupportedException("Run the compiled installer on Windows.");

      Start(executablePath, workingDirectory, true, options);
      return;
    }

    executablePath = Path.GetFullPath(executablePath);
    var target = ExecutableInspector.ReadTarget(executablePath);

    if (!target.CanRunOnCurrentHost)
      throw new InvalidOperationException($"The build succeeded, but {target} cannot run on this host. Run it on a compatible operating system and architecture.");

    Start(executablePath, workingDirectory, false, options);
  }

  /// <summary>Launches through the Windows shell so the installer can request elevation.</summary>
  /// <param name="executablePath">Path to the compiled installer.</param>
  /// <param name="workingDirectory">Initial directory of the installer.</param>
  public void RunInstaller(string executablePath, string workingDirectory)
  {
    RunConfigured(executablePath, workingDirectory, true, null);
  }

  /// <summary>Publishes completion after the child exits and releases its process handle without stopping the child during IDE shutdown.</summary>
  /// <param name="process">The owned process handle retained until exit observation finishes.</param>
  /// <param name="runId">The identifier published when this application started.</param>
  /// <param name="executablePath">The absolute executable path included in lifecycle notifications.</param>
  /// <returns>A task that completes after publishing the outcome and disposing the process handle.</returns>
  private async Task ObserveExitAsync(Process process, Guid runId, string executablePath)
  {
    try
    {
      await process.WaitForExitAsync().ConfigureAwait(false);
      events?.Publish(new ProgramStateChangedEvent(runId, executablePath, ProgramExecutionState.Completed, process.ExitCode));
    }
    catch (Exception ex)
    {
      events?.Publish(new ProgramStateChangedEvent(runId, executablePath, ProgramExecutionState.Failed, ErrorMessage: ex.Message));
    }
    finally
    {
      process.Dispose();
    }
  }

  /// <summary>Starts the process and observes its exit without blocking the editor.</summary>
  /// <param name="executablePath">Path to the compiled program or installer.</param>
  /// <param name="workingDirectory">Initial directory of the launched process.</param>
  /// <param name="useShell">Whether to launch through the operating system shell.</param>
  /// <param name="options">Optional arguments and environment settings for the child process.</param>
  private void Start(string executablePath, string workingDirectory, bool useShell, ProjectBuildOptions? options)
  {
    var start = new ProcessStartInfo(executablePath)
    {
      UseShellExecute = useShell,
      CreateNoWindow = false,
      WorkingDirectory = workingDirectory,
      Arguments = options?.Arguments ?? "",
    };
    if (!useShell && options != null)
      foreach (var variable in options.EnvironmentVariables)
        start.Environment[variable.Key] = variable.Value;

    var process = Process.Start(start) ?? throw new InvalidOperationException("The compiled program could not be started.");

    var runId = Guid.NewGuid();
    events?.Publish(new ProgramStateChangedEvent(runId, executablePath, ProgramExecutionState.Running));
    _ = ObserveExitAsync(process, runId, executablePath);
  }
}
