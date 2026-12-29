// Copyright Xeno Innovations, Inc. 2026
// See the LICENSE file in the project root for more information.

using Zero.Ide.Extensibility.Build;

namespace Zero.Ide.Services;

public interface IProgramRunner
{
  void Run(string executablePath, string workingDirectory);

  void RunConfigured(string executablePath, string workingDirectory, bool installer, ProjectBuildOptions options);

  void RunInstaller(string executablePath, string workingDirectory) => Run(executablePath, workingDirectory);
}
