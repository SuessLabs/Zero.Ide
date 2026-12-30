// Copyright Xeno Innovations, Inc. 2026
// See the LICENSE file in the project root for more information.

using System.Collections.Generic;

namespace Zero.Ide.Extensibility.Build;

/// <summary>Contains the result of a compiler provider's build.</summary>
/// <param name="ExitCode">The compiler exit code, where zero indicates success.</param>
/// <param name="Output">The diagnostics to display in the IDE.</param>
/// <param name="OutputPath">The executable path used by the IDE to launch a successful build.</param>
public sealed record CompilerProviderResult(int ExitCode, string Output, string OutputPath)
{
  /// <summary>Gets the structured messages reported by the compiler for this attempt.</summary>
  public IReadOnlyList<CompilerDiagnostic> Diagnostics { get; init; } = [];
}
