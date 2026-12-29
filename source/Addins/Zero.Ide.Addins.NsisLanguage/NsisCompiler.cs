// Copyright Xeno Innovations, Inc. 2026
// See the LICENSE file in the project root for more information.

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Threading.Tasks;
using Zero.Ide.Extensibility.Build;

namespace Zero.Ide.Addins.NsisLanguage;

public sealed class NsisCompiler : ICompilerProvider
{
  private const string MakeNsis = "makensis";
  private const string MakeNsisExe = $"{MakeNsis}.exe";

  public Task<CompilerProviderResult> BuildAsync(string compilerPath, string sourcePath, string configuration, bool cleanFirst) =>
    BuildAsync(compilerPath, sourcePath, configuration, cleanFirst, null);

  public async Task<CompilerProviderResult> BuildAsync(string compilerPath, string sourcePath, string configuration, bool cleanFirst, ProjectBuildOptions? options)
  {
    if (!NsisProjectBinding.IsScript(sourcePath) || !File.Exists(sourcePath))
      throw new FileNotFoundException($"Cannot find NSIS startup script '{sourcePath}'.");

    var windows = OperatingSystem.IsWindows();
    var executable = Path.Combine(compilerPath, windows ? MakeNsisExe : MakeNsis);

    if (!Path.IsPathFullyQualified(executable) || !File.Exists(executable))
      throw new FileNotFoundException($"Cannot find {executable}. Check Tools > Options > Languages > NSIS > NSIS Path.");

    var directory = Path.GetDirectoryName(Path.GetFullPath(sourcePath))!;
    var start = new ProcessStartInfo(executable)
    {
      WorkingDirectory = directory,
      UseShellExecute = false,
      CreateNoWindow = true,
      RedirectStandardOutput = true,
      RedirectStandardError = true,
      StandardOutputEncoding = Encoding.UTF8,
      StandardErrorEncoding = Encoding.UTF8,
    };

    if (windows)
    {
      start.ArgumentList.Add("/OUTPUTCHARSET");
      start.ArgumentList.Add("UTF8");
    }

    var prefix = windows ? "/" : "-";
    start.ArgumentList.Add(prefix + "V3");
    if (options?.Properties.GetValueOrDefault("WarningsAsErrors") == "true")
      start.ArgumentList.Add(prefix + "WX");

    var defines = options?.Properties.GetValueOrDefault("Defines") ?? "";
    foreach (var define in defines.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
      start.ArgumentList.Add(prefix + "D" + define);

    start.ArgumentList.Add(Path.GetFullPath(sourcePath));

    using var process = Process.Start(start) ?? throw new InvalidOperationException("Could not start makensis.");
    var stdout = process.StandardOutput.ReadToEndAsync();
    var stderr = process.StandardError.ReadToEndAsync();

    await process.WaitForExitAsync();

    var log = await stdout;
    var diagnostics = log + await stderr;

    if (process.ExitCode != 0)
      return new CompilerProviderResult(process.ExitCode, diagnostics, string.Empty);

    // Use the compiler's expanded OutFile, including defines and included headers.
    using var lines = new StringReader(log);
    string? output = null;

    while (lines.ReadLine() is { } line)
    {
      if (line.StartsWith("Output: \"", StringComparison.Ordinal) && line.EndsWith('"') && line.Length > 10)
        output = Path.GetFullPath(line[9..^1], directory);
    }

    if (output is null || !output.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) || !File.Exists(output))
      return new CompilerProviderResult(
        ExitCode: 1,
        Output: diagnostics + $"\nCould not locate the installer executable reported by {MakeNsis}.",
        OutputPath: string.Empty);

    return new CompilerProviderResult(0, diagnostics, output);
  }

  public void Clean(string sourcePath, string configuration)
  {
    // MakeNSIS always rebuilds the entire installer and has no intermediate artifacts.
  }
}
