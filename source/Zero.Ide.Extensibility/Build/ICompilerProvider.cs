// Copyright Xeno Innovations, Inc. 2026
// See the LICENSE file in the project root for more information.

using System;
using System.Threading.Tasks;

namespace Zero.Ide.Extensibility.Build;

/// <summary>Implements compilation and artifact cleanup for a toolchain contributed to the IDE.</summary>
public interface ICompilerProvider
{
  /// <summary>Builds a saved source file and reports the output executable and compiler diagnostics.</summary>
  /// <param name="compilerPath">The configured compiler executable path.</param>
  /// <param name="sourcePath">The absolute path to the saved source file.</param>
  /// <param name="configuration">The effective build configuration, including Debug for standalone debugger launches.</param>
  /// <param name="cleanFirst">Whether to remove the previous build artifacts before compiling.</param>
  /// <returns>The result of the compiler attempt.</returns>
  Task<CompilerProviderResult> BuildAsync(string compilerPath, string sourcePath, string configuration, bool cleanFirst);

  /// <summary>Builds a project source with its additional include directories and optional entry label.</summary>
  /// <param name="compilerPath">The configured compiler executable path.</param>
  /// <param name="sourcePath">The absolute path to the entry source file.</param>
  /// <param name="configuration">The effective build configuration.</param>
  /// <param name="cleanFirst">Whether to clean the existing output first.</param>
  /// <param name="options">The project build settings.</param>
  /// <returns>The result of the compiler attempt.</returns>
  Task<CompilerProviderResult> BuildAsync(string compilerPath, string sourcePath, string configuration, bool cleanFirst, ProjectBuildOptions options) =>
    throw new NotSupportedException("This compiler provider does not support project build options.");

  /// <summary>Builds with live output and cancellation, falling back to the original provider methods.</summary>
  /// <param name="compilerPath">Configured compiler executable or directory.</param>
  /// <param name="sourcePath">Absolute startup source path.</param>
  /// <param name="configuration">Selected build configuration.</param>
  /// <param name="cleanFirst">Whether to clean existing artifacts.</param>
  /// <param name="options">Project settings or null for standalone builds.</param>
  /// <param name="context">Live output and cancellation for this attempt.</param>
  Task<CompilerProviderResult> BuildWithProgressAsync(string compilerPath, string sourcePath, string configuration,
    bool cleanFirst, ProjectBuildOptions? options, CompilerBuildContext context) =>
    options is null ? BuildAsync(compilerPath, sourcePath, configuration, cleanFirst)
      : BuildAsync(compilerPath, sourcePath, configuration, cleanFirst, options);

  /// <summary>Removes the generated artifacts for a source file and configuration.</summary>
  /// <param name="sourcePath">The absolute path to the source file.</param>
  /// <param name="configuration">The configuration whose artifacts should be removed.</param>
  void Clean(string sourcePath, string configuration);

  /// <summary>Removes artifacts for the selected project build, including custom output locations.</summary>
  /// <param name="sourcePath">Absolute path to the startup source.</param>
  /// <param name="configuration">Name of the configuration to clean.</param>
  /// <param name="options">Project settings used to determine the generated paths.</param>
  void Clean(string sourcePath, string configuration, ProjectBuildOptions options) => Clean(sourcePath, configuration);
}
