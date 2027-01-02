// Copyright Xeno Innovations, Inc. 2026
// See the LICENSE file in the project root for more information.

using System;
using System.Collections.Generic;

namespace Zero.Ide.Extensibility.Build;

/// <summary>Describes a completed compiler attempt.</summary>
/// <param name="ExecutionId">The workflow identifier for this attempt.</param>
/// <param name="SourcePath">The absolute source file path.</param>
/// <param name="Configuration">The effective build configuration.</param>
/// <param name="Succeeded">Whether compilation succeeded.</param>
/// <param name="Output">The compiler output or exception message.</param>
public sealed record IdeBuildCompletedEvent(Guid ExecutionId, string SourcePath, string Configuration, bool Succeeded, string Output)
{
  /// <summary>Gets the structured messages reported by the compiler for this attempt.</summary>
  public IReadOnlyList<CompilerDiagnostic> Diagnostics { get; init; } = [];
}
