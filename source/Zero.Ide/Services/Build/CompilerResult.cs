// Copyright Xeno Innovations, Inc. 2026
// See the LICENSE file in the project root for more information.

namespace Zero.Ide.Services.Build;

/// <summary>Captures the compiler process result and the location of its output.</summary>
/// <param name="ExitCode">Exit code reported by the compiler.</param>
/// <param name="Output">Captured compiler messages and diagnostics.</param>
/// <param name="OutputPath">Path reported for the compiled artifact.</param>
public sealed record CompilerResult(int ExitCode, string Output, string OutputPath)
{
  /// <summary>Gets whether the compiler exited with code zero.</summary>
  public bool Succeeded => ExitCode == 0;
}
