// Copyright Xeno Innovations, Inc. 2026
// See the LICENSE file in the project root for more information.

using System.Threading.Tasks;

namespace Zero.Ide.Extensibility;

/// <summary>Implements compilation and artifact cleanup for a toolchain contributed to the IDE.</summary>
public interface ICompilerProvider
{
  /// <summary>Builds a saved source file and reports the output executable and compiler diagnostics.</summary>
  /// <param name="compilerPath">The configured compiler executable path.</param>
  /// <param name="sourcePath">The absolute path to the saved source file.</param>
  /// <param name="configuration">The effective build configuration, including Debug for debugger launches.</param>
  /// <param name="cleanFirst">Whether to remove the previous build artifacts before compiling.</param>
  /// <returns>The result of the compiler attempt.</returns>
  Task<CompilerProviderResult> BuildAsync(string compilerPath, string sourcePath, string configuration, bool cleanFirst);

  /// <summary>Removes the generated artifacts for a source file and configuration.</summary>
  /// <param name="sourcePath">The absolute path to the source file.</param>
  /// <param name="configuration">The configuration whose artifacts should be removed.</param>
  void Clean(string sourcePath, string configuration);
}

/// <summary>Contains the result of a compiler provider's build.</summary>
/// <param name="ExitCode">The compiler exit code, where zero indicates success.</param>
/// <param name="Output">The diagnostics to display in the IDE.</param>
/// <param name="OutputPath">The executable path used by the IDE to launch a successful build.</param>
public sealed record CompilerProviderResult(int ExitCode, string Output, string OutputPath);
