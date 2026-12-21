// Copyright Xeno Innovations, Inc. 2026
// See the LICENSE file in the project root for more information.

using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Zero.Ide.Extensibility;

namespace Zero.Ide.Addins.Git;

/// <summary>Reads and formats repository status using Git's stable, NUL-delimited porcelain format.</summary>
internal static class GitStatus
{
  /// <summary>Finds the repository root so porcelain paths can be used from nested workspaces.</summary>
  /// <param name="workspacePath">The open workspace directory.</param>
  /// <param name="token">Cancels repository discovery.</param>
  /// <returns>The absolute path of the repository root.</returns>
  internal static async Task<string> FindRootAsync(string workspacePath, CancellationToken token)
  {
    var result = await RunAsync(workspacePath, ["rev-parse", "--show-toplevel"], token).ConfigureAwait(false);
    if (result.ExitCode != 0)
      throw new InvalidOperationException(result.Error);

    return result.Output.TrimEnd('\r', '\n');
  }

  /// <summary>Creates a readable file label while keeping the underlying Git path intact.</summary>
  /// <param name="change">The file and version represented by this entry.</param>
  /// <returns>The displayed path and status.</returns>
  internal static string Label(GitChange change)
  {
    var path = DisplayPath(change.Path);
    if (change.OriginalPath is { } original)
      path = $"{DisplayPath(original)} → {path}";

    return $"{path} — {DescribeChange(change.Code)}";
  }

  /// <summary>Reads the branch and changes from the repository containing the workspace folder.</summary>
  /// <param name="workspacePath">The absolute path of the open workspace folder.</param>
  /// <param name="cancellationToken">Cancels the Git subprocess when the request expires or is superseded.</param>
  /// <returns>The Git panel heading and the repository's changed files.</returns>
  internal static async Task<GitChanges> ReadAsync(string workspacePath, CancellationToken cancellationToken)
  {
    var result = await RunAsync(workspacePath, ["status", "--porcelain=v1", "--branch", "-z", "--untracked-files=all"], cancellationToken)
      .ConfigureAwait(false);
    if (result.ExitCode == 0)
      return Parse(result.Output);

    return new GitChanges(result.Error.Contains("not a git repository", StringComparison.Ordinal)
      ? "The open workspace is not in a Git repository."
      : result.Error, []);
  }

  /// <summary>Runs Git and captures both output streams.</summary>
  /// <param name="workspacePath">The directory Git should operate in.</param>
  /// <param name="arguments">The command and its arguments, passed without shell expansion.</param>
  /// <param name="cancellationToken">Cancels a superseded or timed-out command.</param>
  /// <returns>The exit code, output, and error text from Git.</returns>
  internal static async Task<(int ExitCode, string Output, string Error)> RunAsync(
    string workspacePath,
    IReadOnlyList<string> arguments,
    CancellationToken cancellationToken)
  {
    var start = new ProcessStartInfo("git")
    {
      UseShellExecute = false,
      CreateNoWindow = true,
      RedirectStandardOutput = true,
      RedirectStandardError = true,
      StandardOutputEncoding = Encoding.UTF8,
      StandardErrorEncoding = Encoding.UTF8,
    };

    foreach (var argument in new[] { "-C", workspacePath, "--no-optional-locks", "--literal-pathspecs", "-c", "core.fsmonitor=false" })
      start.ArgumentList.Add(argument);

    foreach (var argument in arguments)
      start.ArgumentList.Add(argument);

    start.Environment["LC_ALL"] = "C";
    foreach (var variable in new[] { "GIT_DIR", "GIT_WORK_TREE", "GIT_INDEX_FILE", "GIT_COMMON_DIR" })
      start.Environment.Remove(variable);

    using var process = new Process { StartInfo = start };
    try
    {
      process.Start();
    }
    catch (Win32Exception ex) when (ex.NativeErrorCode == 2)
    {
      return (-1, string.Empty, "Git was not found on PATH. Install Git and restart Zero IDE.");
    }

    var output = process.StandardOutput.ReadToEndAsync();
    var error = process.StandardError.ReadToEndAsync();

    try
    {
      await process.WaitForExitAsync(cancellationToken).ConfigureAwait(false);
    }
    catch (OperationCanceledException)
    {
      try { process.Kill(entireProcessTree: true); }
      catch (InvalidOperationException) { } // Git may have exited as cancellation arrived.

      throw;
    }

    var message = (await error.ConfigureAwait(false)).Trim();
    return (process.ExitCode, await output.ConfigureAwait(false), message.Length == 0 && process.ExitCode != 0
      ? $"Git exited with code {process.ExitCode}."
      : message);
  }

  /// <summary>Translates a Git change code into a label for the panel.</summary>
  /// <param name="code">The index or working-tree change code.</param>
  /// <returns>The description of that change.</returns>
  private static string DescribeChange(char code) => code switch
  {
    'A' => "Added",
    'M' => "Modified",
    'D' => "Deleted",
    'R' => "Renamed",
    'C' => "Copied",
    'T' => "Type changed",
    '?' => "Untracked",
    'U' => "Conflict",
    _ => code.ToString(),
  };

  /// <summary>Keeps filenames containing line breaks or tabs on one display line.</summary>
  /// <param name="path">The unquoted path reported by Git.</param>
  /// <returns>The path with control whitespace escaped for display.</returns>
  private static string DisplayPath(string path) =>
    path.Replace("\r", "\\r", StringComparison.Ordinal)
        .Replace("\n", "\\n", StringComparison.Ordinal)
        .Replace("\t", "\\t", StringComparison.Ordinal);

  /// <summary>Reads the branch and separates index changes from working tree changes.</summary>
  /// <param name="output">The NUL-delimited porcelain status output.</param>
  /// <returns>The branch heading and separate entries for each changed version of a file.</returns>
  private static GitChanges Parse(string output)
  {
    const string UnbornPrefix = "No commits yet on ";

    var entries = output.Split('\0');
    var header = entries[0].StartsWith("## ", StringComparison.Ordinal) ? entries[0][3..] : string.Empty;
    var upstream = header.IndexOf("...", StringComparison.Ordinal);
    var branch = upstream < 0 ? header : header[..upstream];

    if (branch.StartsWith(UnbornPrefix, StringComparison.Ordinal))
      branch = branch[UnbornPrefix.Length..] + " (no commits yet)";
    else if (branch == "HEAD (no branch)")
      branch = "Detached HEAD";

    var changes = new List<GitChange>();
    for (var i = 1; i < entries.Length; i++)
    {
      var entry = entries[i];
      if (entry.Length < 3)
        continue;

      var index = entry[0];
      var worktree = entry[1];
      var path = entry[3..];

      var original = (index is 'R' or 'C' || worktree is 'R' or 'C') && i + 1 < entries.Length
        ? entries[++i]
        : null;

      if (index == '?' && worktree == '?')
        changes.Add(new GitChange(path, null, false, '?'));
      else if (index == 'U' || worktree == 'U' || entry[..2] is "AA" or "DD")
        changes.Add(new GitChange(path, null, false, 'U'));
      else
      {
        if (index != ' ')
          changes.Add(new GitChange(path, index is 'R' or 'C' ? original : null, true, index));
        if (worktree != ' ')
          changes.Add(new GitChange(path, worktree is 'R' or 'C' ? original : null, false, worktree));
      }
    }

    return new GitChanges(changes.Count == 0
      ? $"Branch: {branch}\nWorking tree is clean."
      : $"Branch: {branch}", changes);
  }
}

/// <summary>Contains the Git panel heading and the repository changes.</summary>
/// <param name="Heading">The branch or an explanation when status is unavailable.</param>
/// <param name="Files">The staged and unstaged file entries.</param>
internal sealed record GitChanges(string Heading, IReadOnlyList<GitChange> Files);

/// <summary>Identifies a changed version of a file in the Git tree.</summary>
/// <param name="Path">The repository-relative file path.</param>
/// <param name="OriginalPath">The old path of a rename or copy, if available.</param>
/// <param name="Staged">Whether to compare HEAD with the index.</param>
/// <param name="Code">The porcelain change type.</param>
internal sealed record GitChange(string Path, string? OriginalPath, bool Staged, char Code);
