// Copyright Xeno Innovations, Inc. 2026
// See the LICENSE file in the project root for more information.

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using Zero.Ide.Extensibility.Build;

namespace Zero.Ide.Addins.NsisLanguage;

public sealed class NsisCompiler : ICompilerProvider
{
  private const string MakeNsis = "makensis";
  private const string MakeNsisExe = $"{MakeNsis}.exe";

  public Task<CompilerProviderResult> BuildAsync(string compilerPath, string sourcePath, string configuration, bool cleanFirst) =>
    BuildAsync(compilerPath, sourcePath, configuration, cleanFirst, null);

  public Task<CompilerProviderResult> BuildAsync(string compilerPath, string sourcePath, string configuration, bool cleanFirst, ProjectBuildOptions? options) =>
    BuildWithProgressAsync(compilerPath, sourcePath, configuration, cleanFirst, options, new CompilerBuildContext());

  /// <inheritdoc />
  public async Task<CompilerProviderResult> BuildWithProgressAsync(string compilerPath, string sourcePath, string configuration,
    bool cleanFirst, ProjectBuildOptions? options, CompilerBuildContext context)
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
    var (log, stderr) = await context.CaptureAsync(process);
    var diagnostics = (log + stderr).Trim();
    var messages = ParseDiagnostics(diagnostics, directory, process.ExitCode);

    if (process.ExitCode != 0)
      return new CompilerProviderResult(process.ExitCode, diagnostics, string.Empty) { Diagnostics = messages };

    // Use the compiler's expanded OutFile, including defines and included headers.
    using var lines = new StringReader(log);
    string? output = null;

    while (lines.ReadLine() is { } line)
    {
      if (line.StartsWith("Output: \"", StringComparison.Ordinal) && line.EndsWith('"') && line.Length > 10)
        output = Path.GetFullPath(line[9..^1], directory);
    }

    if (output is null || !output.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) || !File.Exists(output))
    {
      var message = $"Could not locate the installer executable reported by {MakeNsis}.";
      messages.Add(new CompilerDiagnostic(DiagnosticSeverity.Error, message));
      return new CompilerProviderResult(1, diagnostics + Environment.NewLine + message, string.Empty) { Diagnostics = messages };
    }

    return new CompilerProviderResult(0, diagnostics, output) { Diagnostics = messages };
  }

  /// <summary>Pairs MakeNSIS errors with their script locations and extracts numbered warnings.</summary>
  /// <param name="output">Compiler messages from both streams.</param>
  /// <param name="directory">Working directory for relative script paths.</param>
  /// <param name="exitCode">Process result used for unstructured failures.</param>
  private static List<CompilerDiagnostic> ParseDiagnostics(string output, string directory, int exitCode)
  {
    const RegexOptions options = RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.NonBacktracking;
    var items = new List<CompilerDiagnostic>();
    using var reader = new StringReader(output);
    string? previous = null;

    while (reader.ReadLine()?.Trim() is { } text)
    {
      if (text.Length == 0)
        continue;

      var warning = Regex.Match(text, @"^warning(?:\s+(\d+))?:\s*(.+?)(?:\s+\((.+):(\d+)\))?$", options);
      var error = Regex.Match(text, @"error in script:?\s+""(.+)"" on line (\d+)", options);

      if (warning.Success)
      {
        // TODO: Validate 'warning.Groups' indices and counts against the regex pattern to avoid silent failures.
        // warning.Groups: 0=entire match, 1=warning number, 2=message, 3=file path, 4=line number
        var fields = warning.Groups;

        int.TryParse(fields[4].Value, out var line);

        var file = fields[3].Success ? Path.GetFullPath(fields[3].Value, directory) : null;
        items.Add(new CompilerDiagnostic(DiagnosticSeverity.Warning, fields[2].Value, file, line, Code: fields[1].Value));
      }
      else if (error.Success && !items.Exists(item => item.Severity == DiagnosticSeverity.Error))
      {
        int.TryParse(error.Groups[2].Value, out var line);
        var file = Path.GetFullPath(error.Groups[1].Value, directory);
        items.Add(new CompilerDiagnostic(DiagnosticSeverity.Error, previous ?? text, file, line));
      }

      previous = text;
    }

    if (exitCode != 0 && !items.Exists(item => item.Severity == DiagnosticSeverity.Error))
      items.Add(new CompilerDiagnostic(DiagnosticSeverity.Error, output.Length == 0 ? $"MakeNSIS exited with code {exitCode}." : output));

    return items;
  }

  public void Clean(string sourcePath, string configuration)
  {
    // MakeNSIS always rebuilds the entire installer and has no intermediate artifacts.
  }
}
