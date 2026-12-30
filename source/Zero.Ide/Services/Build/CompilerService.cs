// Copyright Xeno Innovations, Inc. 2026
// See the LICENSE file in the project root for more information.

using System.Threading.Tasks;
using Zero.Ide.Addins;
using Zero.Ide.Extensibility.Build;
using Zero.Ide.Services.Workspace;

namespace Zero.Ide.Services.Build;

/// <summary>Routes build and clean requests to the provider registered for the saved input.</summary>
/// <param name="addins">The shared registry used to activate compiler add-ins.</param>
public sealed class CompilerService(AddinHost addins) : ICompilerService
{
  /// <summary>Gets the workspace loader associated with the compiler registry.</summary>
  internal ProjectWorkspaceLoader Workspaces => addins.Workspaces;

  /// <inheritdoc />
  public async Task<CompilerResult> BuildAsync(string compilerPath, string sourcePath, string configuration, bool cleanFirst)
  {
    var result = await Provider(sourcePath).BuildAsync(compilerPath, sourcePath, configuration, cleanFirst);
    return new CompilerResult(result.ExitCode, result.Output, result.OutputPath) { Diagnostics = result.Diagnostics };
  }

  /// <inheritdoc />
  public async Task<CompilerResult> BuildAsync(string compilerPath, string sourcePath, string configuration, bool cleanFirst, ProjectBuildOptions options)
  {
    var result = await Provider(sourcePath).BuildAsync(compilerPath, sourcePath, configuration, cleanFirst, options);
    return new CompilerResult(result.ExitCode, result.Output, result.OutputPath) { Diagnostics = result.Diagnostics };
  }

  /// <inheritdoc />
  public void Clean(string sourcePath, string configuration) =>
    Provider(sourcePath).Clean(sourcePath, configuration);

  /// <inheritdoc />
  public void Clean(string sourcePath, string configuration, ProjectBuildOptions options) =>
    Provider(sourcePath).Clean(sourcePath, configuration, options);

  /// <inheritdoc cref="ICompilerProvider.BuildWithProgressAsync"/>
  internal async Task<CompilerResult> BuildWithProgressAsync(string compilerPath, string sourcePath, string configuration,
    bool cleanFirst, ProjectBuildOptions? options, CompilerBuildContext context)
  {
    var result = await Provider(sourcePath).BuildWithProgressAsync(compilerPath, sourcePath, configuration, cleanFirst, options, context);
    return new CompilerResult(result.ExitCode, result.Output, result.OutputPath) { Diagnostics = result.Diagnostics };
  }

  /// <summary>Resolves the compiler for a saved source file.</summary>
  /// <param name="sourcePath">Local source file selected for the operation.</param>
  /// <returns>The provider registered for the source binding's compiler ID.</returns>
  private ICompilerProvider Provider(string sourcePath) =>
    addins.GetCompiler(Workspaces.Bindings.RequireCompiler(sourcePath).CompilerId);
}
