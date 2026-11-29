// Copyright Xeno Innovations, Inc. 2026
// See the LICENSE file in the project root for more information.

using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Zero.Ide.Extensibility;

namespace Zero.Ide.Addins.Git;

/// <summary>Reads the selected Git comparison and aligns its patch hunks for the IDE.</summary>
internal static class GitDiff
{
  /// <summary>Compares the versions represented by a staged or unstaged tree entry.</summary>
  /// <param name="workspacePath">The workspace from which to discover the repository root.</param>
  /// <param name="change">The selected Git status entry.</param>
  /// <param name="token">Cancels Git commands when the document request expires.</param>
  /// <returns>The aligned diff and its version labels.</returns>
  internal static async Task<IdeDiff> ReadAsync(string workspacePath, GitChange change, CancellationToken token)
  {
    var root = await GitStatus.RunAsync(workspacePath, ["rev-parse", "--show-toplevel"], token).ConfigureAwait(false);
    if (root.ExitCode != 0)
      throw new InvalidOperationException(root.Error);

    List<string> arguments = ["diff", "--no-color", "--no-ext-diff", "--no-textconv", "--no-relative", "--unified=3"];
    if (change.Staged)
      arguments.Add("--cached");

    if (change.Code == 'U')
      arguments.Add("--ours");

    if (change.Code == '?')
    {
      arguments.Add("--no-index");
      arguments.Add("--");
      arguments.Add("/dev/null");
      arguments.Add("./" + change.Path);
    }
    else
    {
      arguments.Add("--find-renames");
      arguments.Add("--");
      arguments.Add(change.Path);
      if (change.OriginalPath is { } original)
        arguments.Add(original);
    }

    var patch = await GitStatus.RunAsync(root.Output.TrimEnd('\r', '\n'), arguments, token).ConfigureAwait(false);
    if (patch.ExitCode != 0 && !(change.Code == '?' && patch.ExitCode == 1 && patch.Output.Length != 0))
      throw new InvalidOperationException(patch.Error);

    var leftTitle = change.Staged ? "HEAD" : change.Code switch
    {
      '?' => "New file",
      'U' => "Ours",
      _ => "Index",
    };
    return new IdeDiff(leftTitle, change.Staged ? "Index" : "Working tree", Align(patch.Output));
  }

  /// <summary>Aligns context lines and pairs adjacent deletions and additions within each Git hunk.</summary>
  /// <param name="patch">The unified patch emitted by Git.</param>
  /// <returns>Rows for a side-by-side comparison, or a description for metadata-only changes.</returns>
  private static IReadOnlyList<IdeDiffRow> Align(string patch)
  {
    var rows = new List<IdeDiffRow>();
    var removed = new List<string>();
    var added = new List<string>();
    using var reader = new StringReader(patch);
    int before = 0, after = 0;
    bool inHunk = false;
    while (reader.ReadLine() is { } line)
    {
      if (line.StartsWith("@@ ", StringComparison.Ordinal))
      {
        FlushChanges();
        var ranges = line.Split(' ');
        before = LineStart(ranges[1]);
        after = LineStart(ranges[2]);
        rows.Add(new IdeDiffRow(line, line));
        inHunk = true;
      }
      else if (line.StartsWith("diff --git ", StringComparison.Ordinal))
      {
        FlushChanges();
        inHunk = false;
      }
      else if (inHunk && line.Length != 0)
      {
        switch (line[0])
        {
          case '-':
            removed.Add($"{before++,5}  {line[1..]}");
            break;
          case '+':
            added.Add($"{after++,5}  {line[1..]}");
            break;
          case ' ':
            FlushChanges();
            rows.Add(new IdeDiffRow($"{before++,5}  {line[1..]}", $"{after++,5}  {line[1..]}"));
            break;
        }
      }
      else if (line.StartsWith("Binary files ", StringComparison.Ordinal))
      {
        rows.Add(new IdeDiffRow("Binary file", "Binary file changed"));
      }
      else if (line.StartsWith("rename from ", StringComparison.Ordinal) || line.StartsWith("old mode ", StringComparison.Ordinal))
      {
        rows.Add(new IdeDiffRow(line, string.Empty));
      }
      else if (line.StartsWith("rename to ", StringComparison.Ordinal) || line.StartsWith("new mode ", StringComparison.Ordinal))
      {
        rows.Add(new IdeDiffRow(string.Empty, line));
      }
    }

    FlushChanges();
    if (rows.Count == 0)
      rows.Add(new IdeDiffRow(string.Empty, "No textual changes."));

    return rows;

    void FlushChanges()
    {
      for (var i = 0; i < Math.Max(removed.Count, added.Count); i++)
      {
        var hasOld = i < removed.Count;
        var hasNew = i < added.Count;
        rows.Add(new IdeDiffRow(hasOld ? removed[i] : string.Empty, hasNew ? added[i] : string.Empty, hasOld, hasNew));
      }

      removed.Clear();
      added.Clear();
    }
  }

  /// <summary>Reads the starting line from a signed unified-diff range.</summary>
  /// <param name="range">A Git hunk range such as -12,3.</param>
  /// <returns>The original or modified line number at the start of the hunk.</returns>
  private static int LineStart(string range)
  {
    var end = range.IndexOf(',');
    return int.Parse(range.AsSpan(1, (end < 0 ? range.Length : end) - 1), System.Globalization.CultureInfo.InvariantCulture);
  }
}
