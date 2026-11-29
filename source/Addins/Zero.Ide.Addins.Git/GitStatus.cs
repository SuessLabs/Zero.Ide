// Copyright Xeno Innovations, Inc. 2026
// See the LICENSE file in the project root for more information.

using System;
using System.ComponentModel;
using System.Diagnostics;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace Zero.Ide.Addins.Git;

/// <summary>Reads and formats repository status using Git's stable, NUL-delimited porcelain format.</summary>
internal static class GitStatus
{
  /// <summary>Reads the branch and changes from the repository containing the workspace folder.</summary>
  /// <param name="workspacePath">The absolute path of the open workspace folder.</param>
  /// <param name="cancellationToken">Cancels the Git subprocess when the request expires or is superseded.</param>
  /// <returns>The display text for the Git panel.</returns>
  internal static async Task<string> ReadAsync(string workspacePath, CancellationToken cancellationToken)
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

    foreach (var argument in new[] { "-C", workspacePath, "--no-optional-locks", "-c", "core.fsmonitor=false",
      "status", "--porcelain=v1", "--branch", "-z", "--untracked-files=all" })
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
      return "Git was not found on PATH. Install Git and restart Zero IDE.";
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

    if (process.ExitCode == 0)
      return Format(await output.ConfigureAwait(false));

    var message = (await error.ConfigureAwait(false)).Trim();
    return message.Contains("not a git repository", StringComparison.Ordinal)
      ? "The open workspace is not in a Git repository."
      : $"Git status failed (exit code {process.ExitCode}).{Environment.NewLine}{message}";
  }

  /// <summary>Formats the branch header and staged, unstaged, untracked, and conflicted paths.</summary>
  /// <param name="output">The NUL-delimited porcelain status output.</param>
  /// <returns>The branch and change list ready for display.</returns>
  private static string Format(string output)
  {
    var entries = output.Split('\0');
    var header = entries[0].StartsWith("## ", StringComparison.Ordinal) ? entries[0][3..] : string.Empty;
    var upstream = header.IndexOf("...", StringComparison.Ordinal);
    var branch = upstream < 0 ? header : header[..upstream];
    const string unbornPrefix = "No commits yet on ";
    if (branch.StartsWith(unbornPrefix, StringComparison.Ordinal))
      branch = branch[unbornPrefix.Length..] + " (no commits yet)";
    else if (branch == "HEAD (no branch)")
      branch = "Detached HEAD";

    var text = new StringBuilder().Append("Branch: ").AppendLine(branch).AppendLine().AppendLine("Changed files");
    var count = 0;
    for (var i = 1; i < entries.Length; i++)
    {
      var entry = entries[i];
      if (entry.Length < 3)
        continue;

      var index = entry[0];
      var worktree = entry[1];
      var path = DisplayPath(entry[3..]);
      if ((index is 'R' or 'C' || worktree is 'R' or 'C') && i + 1 < entries.Length)
        path = $"{DisplayPath(entries[++i])} → {path}";

      text.Append("  ").Append(path).Append(" — ");
      if (index == '?' && worktree == '?')
        text.Append("Untracked");
      else if (index == 'U' || worktree == 'U' || entry[..2] is "AA" or "DD")
        text.Append("Conflict");
      else
      {
        if (index != ' ')
          text.Append("Staged: ").Append(DescribeChange(index));
        if (worktree != ' ')
        {
          if (index != ' ')
            text.Append(", ");
          text.Append("Unstaged: ").Append(DescribeChange(worktree));
        }
      }

      text.AppendLine();
      count++;
    }

    if (count == 0)
      text.AppendLine("  Working tree is clean.");

    return text.AppendLine().Append("Choose Tools > Git to refresh.").ToString();
  }

  /// <summary>Keeps filenames containing line breaks or tabs on one display line.</summary>
  /// <param name="path">The unquoted path reported by Git.</param>
  /// <returns>The path with control whitespace escaped for display.</returns>
  private static string DisplayPath(string path) =>
    path.Replace("\r", "\\r", StringComparison.Ordinal)
        .Replace("\n", "\\n", StringComparison.Ordinal)
        .Replace("\t", "\\t", StringComparison.Ordinal);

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
    _ => code.ToString(),
  };
}
