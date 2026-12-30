// Copyright Xeno Innovations, Inc. 2026
// See the LICENSE file in the project root for more information.

using System;
using System.Threading.Tasks;
using Zero.Ide.Extensibility.Build;
using Zero.Ide.Extensibility.Projects;

namespace Zero.Ide.Services.Execution;

/// <summary>Describes one save, build, and optional launch workflow.</summary>
/// <param name="CompilerPath">The configured compiler path for the initial build target.</param>
/// <param name="Configuration">The selected project configuration. Standalone debugging uses Debug.</param>
/// <param name="CleanFirst">Whether the compiler service should remove existing output before building.</param>
/// <param name="Mode">Whether to build only, build and run, or build and start debugging.</param>
/// <param name="SaveSourceAsync">The callback that saves the active document and returns its absolute path, or null when saving is canceled.</param>
/// <param name="StartDebuggerAsync">The callback receiving the compiled executable path and source path to start debugging; required only in debug mode.</param>
/// <param name="ProjectOptions">The project settings for a workspace build, if applicable.</param>
public sealed record EditorExecutionRequest(
  string CompilerPath,
  string Configuration,
  bool CleanFirst,
  BuildExecutionMode Mode,
  Func<Task<string?>> SaveSourceAsync,
  Func<string, string, Task>? StartDebuggerAsync = null,
  ProjectBuildOptions? ProjectOptions = null)
{
  /// <summary>Gets the settings section for compiler validation before the document is saved.</summary>
  internal string? OptionsKey { get; init; }

  /// <summary>Gets the optional output and cancellation hooks for this attempt.</summary>
  internal CompilerBuildContext? BuildContext { get; init; }

  /// <summary>Resolves the compiler again if Save As changed the file type.</summary>
  internal Func<IProjectBinding, string>? ResolveCompilerPath { get; init; }
}
