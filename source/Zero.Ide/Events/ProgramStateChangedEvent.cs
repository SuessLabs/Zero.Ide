// Copyright Xeno Innovations, Inc. 2026
// See the LICENSE file in the project root for more information.

using System;

namespace Zero.Ide.Events;

/// <summary>Identifies the lifecycle of an application launched without the debugger.</summary>
public enum ProgramExecutionState
{
  /// <summary>The operating system successfully started the application.</summary>
  Running,

  /// <summary>The application exited and its exit code is available.</summary>
  Completed,

  /// <summary>Monitoring the launched application failed.</summary>
  Failed,
}

/// <summary>Signals application launch and exit through one ordered event type, independently of compiler completion.</summary>
/// <param name="RunId">The identifier shared by this application's running and completion notifications.</param>
/// <param name="ExecutablePath">The fully qualified path of the launched executable.</param>
/// <param name="State">Whether the application is running, completed, or could not be monitored.</param>
/// <param name="ExitCode">The application's exit code on completion, or null while running or when monitoring fails.</param>
/// <param name="ErrorMessage">The monitoring failure description, or null during normal execution and completion.</param>
public sealed record ProgramStateChangedEvent(Guid RunId, string ExecutablePath, ProgramExecutionState State,
  int? ExitCode = null, string? ErrorMessage = null) : IdeEvent;
