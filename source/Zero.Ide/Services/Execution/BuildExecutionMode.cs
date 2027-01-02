// Copyright Xeno Innovations, Inc. 2026
// See the LICENSE file in the project root for more information.

namespace Zero.Ide.Services.Execution;

/// <summary>Compiler build execution modes.</summary>
public enum BuildExecutionMode
{
  /// <summary>Compile without launching the output.</summary>
  Build,

  /// <summary>Compile and launch the resulting program or installer.</summary>
  Run,

  /// <summary>Compile with debugging enabled and launch the debugger.</summary>
  Debug,
}
