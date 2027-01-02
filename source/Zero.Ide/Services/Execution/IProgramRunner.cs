// Copyright Xeno Innovations, Inc. 2026
// See the LICENSE file in the project root for more information.

using Zero.Ide.Extensibility.Build;

namespace Zero.Ide.Services.Execution;

/// <summary>Starts compiled applications and installers outside the debugger.</summary>
public interface IProgramRunner
{
  /// <summary>Starts a compatible application in the specified directory.</summary>
  /// <param name="executablePath">Path to the compiled program or installer.</param>
  /// <param name="workingDirectory">Initial directory of the launched process.</param>
  void Run(string executablePath, string workingDirectory);

  /// <summary>Starts a program or installer with the selected configuration's launch settings.</summary>
  /// <param name="executablePath">Path to the compiled program or installer.</param>
  /// <param name="workingDirectory">Initial directory of the launched process.</param>
  /// <param name="installer">Whether the output requires installer launch behavior.</param>
  /// <param name="options">Launch arguments and environment settings for the selected configuration.</param>
  void RunConfigured(string executablePath, string workingDirectory, bool installer, ProjectBuildOptions options);

  /// <summary>Starts an installer, allowing the platform shell to handle elevation when supported.</summary>
  /// <param name="executablePath">Path to the compiled program or installer.</param>
  /// <param name="workingDirectory">Initial directory of the launched process.</param>
  void RunInstaller(string executablePath, string workingDirectory) => Run(executablePath, workingDirectory);
}
