// Copyright Xeno Innovations, Inc. 2026
// See the LICENSE file in the project root for more information.

using System;
using System.Threading.Tasks;
using Zero.Ide.Extensibility.Build;

namespace Zero.Ide.Services.Build;

/// <summary>Builds and cleans standalone sources and project entry files.</summary>
public interface ICompilerService
{
  /// <summary>Compiles a standalone source file.</summary>
  /// <param name="compilerPath">Configured compiler executable path.</param>
  /// <param name="sourcePath">Local source file selected for the operation.</param>
  /// <param name="configuration">Name of the build configuration.</param>
  /// <param name="cleanFirst">Whether to remove previous output before compiling.</param>
  /// <returns>The exit code, compiler output and artifact path.</returns>
  Task<CompilerResult> BuildAsync(string compilerPath, string sourcePath, string configuration, bool cleanFirst);

  /// <summary>Builds a project entry source using the supplied include directories and entry label.</summary>
  /// <param name="compilerPath">The configured compiler executable path.</param>
  /// <param name="sourcePath">The absolute entry source path.</param>
  /// <param name="configuration">The effective build configuration.</param>
  /// <param name="cleanFirst">Whether to clean the previous build output.</param>
  /// <param name="options">The project build settings.</param>
  /// <returns>The compiler diagnostics and output path.</returns>
  Task<CompilerResult> BuildAsync(string compilerPath, string sourcePath, string configuration, bool cleanFirst, ProjectBuildOptions options) =>
    throw new NotSupportedException("This compiler service does not support project build options.");

  /// <summary>Removes build output for a standalone file and configuration.</summary>
  /// <param name="sourcePath">Local source file selected for the operation.</param>
  /// <param name="configuration">Name of the build configuration.</param>
  void Clean(string sourcePath, string configuration);

  /// <summary>Cleans project output, falling back to the standard location when options are unsupported.</summary>
  /// <param name="sourcePath">Local source file selected for the operation.</param>
  /// <param name="configuration">Name of the build configuration.</param>
  /// <param name="options">Project build and launch settings.</param>
  void Clean(string sourcePath, string configuration, ProjectBuildOptions options) => Clean(sourcePath, configuration);
}
