// Copyright Xeno Innovations, Inc. 2026
// See the LICENSE file in the project root for more information.

namespace Zero.Ide.Services.Execution;

/// <summary>Build execution state machine states.</summary>
// TODO: Rename to "BuildExecutionState" or "BuildExecutionStateId" to as it's a state machine's state.
public enum BuildExecutionStateId
{
  /// <summary>Check the initial compiler path and configuration.</summary>
  ValidateCompiler,

  /// <summary>Save the source and obtain its local path.</summary>
  Save,

  /// <summary>Resolve and validate the binding for the saved file.</summary>
  ValidateSource,

  /// <summary>Invoke the compiler for the selected configuration.</summary>
  Build,

  /// <summary>Report successful compilation before deciding whether to launch.</summary>
  Built,

  /// <summary>Start the program, installer or debugger.</summary>
  Launch,

  /// <summary>Report successful completion of the requested workflow.</summary>
  Completed,

  /// <summary>Report that saving or compilation was canceled before launch.</summary>
  Canceled,

  /// <summary>Report a validation, save, compilation or debugger launch failure.</summary>
  Failed,

  /// <summary>Report failure to launch the compiled program without debugging.</summary>
  RunFailed,
}
