// Copyright Xeno Innovations, Inc. 2026
// See the LICENSE file in the project root for more information.

using System;
using Zero.Ide.Services.Build;

namespace Zero.Ide.Services.Execution;

/// <summary>Reports workflow progress or its terminal outcome together with available compilation diagnostics.</summary>
/// <param name="Stage">The current workflow stage or terminal outcome.</param>
/// <param name="Compilation">The completed compiler result, or null before a result is available.</param>
/// <param name="Error">The exception captured during workflow execution, or null when no exception occurred.</param>
public sealed record EditorExecutionUpdate(BuildExecutionStateId Stage, CompilerResult? Compilation = null, Exception? Error = null)
{
  /// <summary>Gets the correlation key for asynchronous compiler notifications.</summary>
  internal Guid ExecutionId { get; init; }
}
