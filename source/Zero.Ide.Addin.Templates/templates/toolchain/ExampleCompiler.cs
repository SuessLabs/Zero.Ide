using System.Threading.Tasks;
using Zero.Ide.Extensibility.Build;

namespace StarterAddin;

/// <summary>Provides the compiler entry points for the companion example project binding.</summary>
public sealed class ExampleCompiler : ICompilerProvider
{
  /// <summary>Reports a failed build until the add-in author implements the compiler invocation.</summary>
  /// <param name="compilerPath">Path to the configured compiler executable.</param>
  /// <param name="sourcePath">Entry source file selected by the project binding.</param>
  /// <param name="configuration">Active build configuration.</param>
  /// <param name="cleanFirst">Whether to remove previous build outputs before compiling.</param>
  /// <returns>A completed task containing a diagnostic and a nonzero exit code.</returns>
  public Task<CompilerProviderResult> BuildAsync(
    string compilerPath, string sourcePath, string configuration, bool cleanFirst)
  {
    // Replace this diagnostic with your compiler invocation.
    return Task.FromResult(new CompilerProviderResult(1, "Configure the example compiler first.", ""));
  }

  /// <summary>Handles a clean request. The starter compiler produces no files to remove.</summary>
  /// <param name="sourcePath">Entry source file whose outputs should be removed.</param>
  /// <param name="configuration">Build configuration to clean.</param>
  public void Clean(string sourcePath, string configuration) { }
}
