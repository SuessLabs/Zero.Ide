// Copyright Xeno Innovations, Inc. 2026
// See the LICENSE file in the project root for more information.

using System.Threading.Tasks;
using Zero.Ide.Addins;
using Zero.Ide.Extensibility;

namespace Zero.Ide.Services;

/// <summary>Delegates the IDE's build and clean requests to the bundled default compiler provider.</summary>
/// <param name="addins">The shared registry used to activate the default compiler add-in.</param>
public sealed class CompilerService(AddinHost addins) : ICompilerService
{
  /// <inheritdoc />
  public async Task<CompilerResult> BuildAsync(string compilerPath, string sourcePath, string configuration, bool cleanFirst)
  {
    var result = await addins.GetDefaultCompiler().BuildAsync(compilerPath, sourcePath, configuration, cleanFirst);
    return new CompilerResult(result.ExitCode, result.Output, result.OutputPath);
  }

  /// <inheritdoc />
  public async Task<CompilerResult> BuildAsync(string compilerPath, string sourcePath, string configuration, bool cleanFirst, ProjectBuildOptions options)
  {
    var result = await addins.GetDefaultCompiler().BuildAsync(compilerPath, sourcePath, configuration, cleanFirst, options);
    return new CompilerResult(result.ExitCode, result.Output, result.OutputPath);
  }

  /// <inheritdoc />
  public void Clean(string sourcePath, string configuration) =>
    addins.GetDefaultCompiler().Clean(sourcePath, configuration);
}
