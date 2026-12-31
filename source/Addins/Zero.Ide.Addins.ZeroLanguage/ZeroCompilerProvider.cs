// Copyright Xeno Innovations, Inc. 2026
// See the LICENSE file in the project root for more information.

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using Zero.Compilation;
using Zero.Dbg;
using Zero.Ide.Extensibility.Build;

namespace Zero.Ide.Addins.ZeroLanguage;

/// <summary>Builds ZASM with the configured Zero CLI and manages its executable and debug map artifacts.</summary>
public sealed class ZeroCompilerProvider : ICompilerProvider
{
  /// <summary>Directory beside the startup source that contains configuration-specific build artifacts.</summary>
  public const string OutputDirectoryName = "bin";

  /// <summary>Directory for object file artifacts.</summary>
  public const string ObjectDirectoryName = "obj";

  private const string LegacyBinaryExtension = ".bin";

  private const string StagingExtension = ".building";

  /// <inheritdoc />
  public Task<CompilerProviderResult> BuildAsync(string compilerPath, string sourcePath, string configuration, bool cleanFirst) =>
    BuildAsync(compilerPath, sourcePath, configuration, cleanFirst, null);

  /// <inheritdoc />
  public Task<CompilerProviderResult> BuildAsync(string compilerPath, string sourcePath, string configuration, bool cleanFirst, ProjectBuildOptions? options) =>
    BuildWithProgressAsync(compilerPath, sourcePath, configuration, cleanFirst, options, new CompilerBuildContext());

  /// <inheritdoc />
  public async Task<CompilerProviderResult> BuildWithProgressAsync(string compilerPath, string sourcePath, string configuration,
    bool cleanFirst, ProjectBuildOptions? options, CompilerBuildContext context)
  {
    if (string.IsNullOrWhiteSpace(compilerPath) ||
        !Path.IsPathFullyQualified(compilerPath) ||
        !File.Exists(compilerPath))
    {
      throw new InvalidOperationException("Select the Zero CLI executable in Tools > Options > Languages > Zero Compiler before building.");
    }

    sourcePath = Path.GetFullPath(sourcePath);
    var outputBasePath = GetOutputBasePath(sourcePath, configuration, options);

    if (!File.Exists(sourcePath))
      throw new FileNotFoundException("Save the source file before building.", sourcePath);

    if (cleanFirst)
      RemoveArtifacts(outputBasePath);

    Directory.CreateDirectory(Path.GetDirectoryName(outputBasePath)!);
    var stagingPath = outputBasePath + "." + Guid.NewGuid().ToString("N") + StagingExtension;
    var entryPath = options?.EntryPoint is null ? null : stagingPath + ZeroProjectBinding.Assembly;
    var published = false;

    var startInfo = new ProcessStartInfo(compilerPath)
    {
      UseShellExecute = false,
      CreateNoWindow = true,
      RedirectStandardOutput = true,
      RedirectStandardError = true,
      WorkingDirectory = Path.GetDirectoryName(sourcePath)!,
    };

    // ArgumentList safely handles paths with spaces, quotes, and shell metacharacters.
    startInfo.ArgumentList.Add(entryPath ?? sourcePath);
    startInfo.ArgumentList.Add(stagingPath);

    if (options is not null)
    {
      foreach (var directory in options.IncludeDirectories)
      {
        startInfo.ArgumentList.Add("-I");
        startInfo.ArgumentList.Add(directory);
      }
    }

    if (options?.DebugSymbols ?? configuration == BuildConstants.DebugConfiguration)
      startInfo.ArgumentList.Add("--debug");

    try
    {
      if (entryPath is not null)
        await WriteEntrySourceAsync(entryPath, sourcePath, options!.EntryPoint!);

      using var process = Process.Start(startInfo)
        ?? throw new InvalidOperationException("The Zero compiler could not be started.");

      var (standardOutput, standardError) = await context.CaptureAsync(process);
      var output = standardOutput + standardError;
      var exitCode = process.ExitCode;
      var outputPath = outputBasePath;

      if (exitCode == 0 && !File.Exists(stagingPath))
      {
        exitCode = -1;
        output += Environment.NewLine + "The compiler reported success but did not produce an output file.";
      }

      if (exitCode == 0)
      {
        // Read the generated format, so cross-compilation and included #TARGET directives work.
        var target = ExecutableInspector.ReadTarget(stagingPath);

        if (target.Format == ExecutableFormat.Pe)
          outputPath += BuildConstants.WindowsExecutableExtension;

        RemoveArtifacts(outputBasePath);
        File.Move(stagingPath, outputPath, overwrite: true);

        if (File.Exists(stagingPath + DebugMap.Extension))
          File.Move(stagingPath + DebugMap.Extension, outputPath + DebugMap.Extension, overwrite: true);

        published = true;
        output = output.Replace(stagingPath, outputPath, StringComparison.Ordinal);
      }

      return new CompilerProviderResult(exitCode, output.Trim(), outputPath)
      {
        Diagnostics = ParseDiagnostics(output, sourcePath, entryPath, exitCode),
      };
    }
    finally
    {
      if (entryPath is not null)
        File.Delete(entryPath);

      if (File.Exists(stagingPath))
        File.Delete(stagingPath);

      if (File.Exists(stagingPath + DebugMap.Extension))
        File.Delete(stagingPath + DebugMap.Extension);

      // A failed build must not leave an older executable that looks like a fresh result.
      if (!published)
        RemoveArtifacts(outputBasePath);
    }
  }

  /// <inheritdoc />
  public void Clean(string sourcePath, string configuration)
  {
    // Delete only the known artifact for this source/configuration, never a source directory.
    RemoveArtifacts(GetOutputBasePath(sourcePath, configuration));
  }

  public void Clean(string sourcePath, string configuration, ProjectBuildOptions options) =>
    RemoveArtifacts(GetOutputBasePath(sourcePath, configuration, options));

  private static string GetOutputBasePath(string sourcePath, string configuration, ProjectBuildOptions? options = null)
  {
    if (!BuildConstants.IsValidName(configuration))
      throw new ArgumentException("Choose a valid build configuration.");

    var name = options?.Properties.GetValueOrDefault("OutputName");
    var folder = options?.Properties.GetValueOrDefault("OutputFolder");

    if ((name != null && !BuildConstants.IsValidName(name)) || (folder != null && !BuildConstants.IsValidName(folder)))
      throw new ArgumentException("Use a simple output name and folder.");

    sourcePath = Path.GetFullPath(sourcePath);

    if (!string.Equals(Path.GetExtension(sourcePath), ZeroProjectBinding.Assembly, StringComparison.OrdinalIgnoreCase))
      throw new ArgumentException($"Only {ZeroProjectBinding.Assembly} source files can be built.");

    return Path.Combine(
      Path.GetDirectoryName(sourcePath)!,
      OutputDirectoryName,
      configuration,
      folder ?? string.Empty,
      name ?? Path.GetFileNameWithoutExtension(sourcePath));
  }

  /// <summary>Reads original source locations from Zero CLI messages, excluding temporary entry shims.</summary>
  /// <param name="output">Combined compiler output.</param>
  /// <param name="source">Absolute entry source path.</param>
  /// <param name="shim">Temporary project entry file, if used.</param>
  /// <param name="exitCode">Process result used for unstructured failures.</param>
  private static List<CompilerDiagnostic> ParseDiagnostics(string output, string source, string? shim, int exitCode)
  {
    var items = new List<CompilerDiagnostic>();
    using var reader = new StringReader(output);
    while (reader.ReadLine() is { } text)
    {
      var match = Regex.Match(
        text,
        @"^(?:(?:Assembly|Unexpected) )?(error|warning):\s*(?:(?:(.+)\((\d+)(?:,(\d+))?\)|Line (\d+)):\s*)?(.+)$",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.NonBacktracking);

      if (!match.Success)
        continue;

      // TODO: Validate 'match.Groups' indices and counts against the regex pattern to avoid silent failures.
      // match.Groups: 0=entire match, 1=severity, 2=file path, 3=line number, 4=column number, 5=line number (alternate), 6=message
      var fields = match.Groups;

      var severity = fields[1].Value.Equals("warning", StringComparison.OrdinalIgnoreCase)
        ? DiagnosticSeverity.Warning : DiagnosticSeverity.Error;

      int.TryParse(fields[3].Success ? fields[3].Value : fields[5].Value, out var line);
      int.TryParse(fields[4].Value, out var column);

      var path = fields[2].Success ? Path.GetFullPath(fields[2].Value, Path.GetDirectoryName(source)!) : source;
      if (path == shim)
      {
        path = source;
        line = column = 0;
      }

      items.Add(new CompilerDiagnostic(severity, fields[6].Value, path, line, column));
    }

    if (exitCode != 0 && !items.Exists(item => item.Severity == DiagnosticSeverity.Error))
      items.Add(new CompilerDiagnostic(DiagnosticSeverity.Error, string.IsNullOrWhiteSpace(output) ? $"Compiler exited with code {exitCode}." : output.Trim(), source));

    return items;
  }

  private static void RemoveArtifacts(string outputBasePath)
  {
    foreach (var path in new[]
    {
      outputBasePath,
      outputBasePath + BuildConstants.WindowsExecutableExtension,
      outputBasePath + LegacyBinaryExtension,
    })
    {
      if (File.Exists(path))
        File.Delete(path);

      if (File.Exists(path + DebugMap.Extension))
        File.Delete(path + DebugMap.Extension);
    }
  }

  /// <summary>Writes a temporary entry shim that jumps to the named label while retaining original source locations.</summary>
  /// <param name="entryPath">The temporary source file to create.</param>
  /// <param name="sourcePath">The original entry source file to include.</param>
  /// <param name="point">The assembly label named in the project.</param>
  private static Task WriteEntrySourceAsync(string entryPath, string sourcePath, string point)
  {
    if (point.Length == 0 || !(char.IsLetter(point[0]) || point[0] is '_' or '.'))
      throw new ArgumentException("The project entry point must be an assembly label.");

    foreach (var character in point)
      if (!(char.IsLetterOrDigit(character) || character is '_' or '.'))
        throw new ArgumentException("The project entry point must be an assembly label.");

    if (sourcePath.Contains('\r') || sourcePath.Contains('\n'))
      throw new ArgumentException("The project entry file path must be on one line.");

    // Complementary conditional jumps force direct label resolution on both encoders and leave the flags unchanged.
    var include = sourcePath.Replace("\"", "\"\"", StringComparison.Ordinal);
    return File.WriteAllTextAsync(entryPath, $"jz {point}\njnz {point}\nusing \"{include}\"\n");
  }
}
