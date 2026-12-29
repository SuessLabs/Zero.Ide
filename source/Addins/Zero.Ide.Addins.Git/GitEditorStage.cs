// Copyright Xeno Innovations, Inc. 2026
// See the LICENSE file in the project root for more information.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using Zero.Ide.Extensibility.Editor;

namespace Zero.Ide.Addins.Git;

/// <summary>Builds staging and unstaging actions for editor-selected line ranges by analyzing Git staged and unstaged diffs.</summary>
/// <remarks>
///   Uses deterministic diff arguments and unified-diff hunk parsing to produce stable patch output.
///   Actions are bound to a validated snapshot and re-check file and index state before applying changes.
/// </remarks>
internal static partial class GitEditorStage
{
  /// <summary>Command-line arguments used for `git diff` to produce deterministic, machine-friendly output.</summary>
  /// <remarks>
  ///   Disables formatting and heuristics that can vary output, omits rename detection, and fixes
  ///   prefixes and line indicators for stable parsing.
  /// </remarks>
  private static readonly string[] DiffArguments =
  [
    "diff", "--no-color", "--no-ext-diff", "--no-textconv", "--no-relative", "--no-renames",
    "--unified=0", "--inter-hunk-context=0", "--diff-algorithm=myers", "--no-indent-heuristic", "--full-index",
    "--src-prefix=a/", "--dst-prefix=b/", "--output-indicator-old=-", "--output-indicator-new=+",
  ];

  /// <summary>
  ///   Matches a unified diff hunk header line and captures start lines and optional line counts
  ///   for removed and added ranges.
  /// </summary>
  /// <remarks>
  ///   Uses named groups <c>before</c>, <c>beforeCount</c>, <c>after</c>, and <c>afterCount</c>; expects
  ///   the header line to end with a newline; evaluated with <c>RegexOptions.Multiline</c> and
  ///   <c>RegexOptions.CultureInvariant</c>.
  ///   Example: <![CDATA[@@ -start[,count] +start[,count] @@]]>
  /// </remarks>
  private static readonly Regex HunkHeader = DiffHeaderRegex();

  /// <summary>
  ///   Builds stage and unstage actions for the specified editor range by reconciling staged and
  ///   unstaged Git hunks with baseline and saved line mappings.
  /// </summary>
  /// <remarks>Returned actions are snapshot-bound and revalidate repository state before applying changes.</remarks>
  /// <param name="filePath">Full path to the file in the working tree.</param>
  /// <param name="baseline">Baseline identifier expected for the current file snapshot.</param>
  /// <param name="savedText">Current saved text used to compute and validate the snapshot.</param>
  /// <param name="range">Baseline and saved line ranges that bound the change to stage or unstage.</param>
  /// <param name="token">Cancellation token for asynchronous operations.</param>
  /// <returns>
  ///   An action set for staging and unstaging matching hunks, or <see langword="null"/> when the file is outside the
  ///   repository scope, the snapshot cannot be read, or the baseline no longer matches.
  /// </returns>
  /// <exception cref="InvalidOperationException">
  ///   Thrown by a returned action if the file or index changes before apply, or if Git fails to apply the generated patch.
  /// </exception>
  public static async Task<EditorChangeStageActions?> GetActionsAsync(
    string filePath,
    string baseline,
    string savedText,
    EditorChangeRange range,
    CancellationToken token)
  {
    var root = await GitStatus.FindRootAsync(Path.GetDirectoryName(filePath)!, token).ConfigureAwait(false);
    var relative = Path.GetRelativePath(root, filePath).Replace(Path.DirectorySeparatorChar, '/');

    if (Path.IsPathRooted(relative) || relative.StartsWith("../", StringComparison.Ordinal))
      return null;

    // Read the current snapshot of the file and its staged and unstaged changes.
    var snapshot = await ReadAsync(root, relative, filePath, savedText, token).ConfigureAwait(false);
    if (snapshot is null || snapshot.Baseline != baseline)
      return null;

    var staged = Parse(snapshot.Staged);
    var unstaged = Parse(snapshot.Unstaged);
    var before = new LineRange(range.BaselineStart, range.BaselineEnd);
    var after = new LineRange(range.SavedStart, range.SavedEnd);

    // Build patches for staging and unstaging hunks that match the selected range,
    // using the other patch to project line positions.
    var stage = BuildPatch(
      unstaged,
      (hunk => after.Contains(hunk.After) &&
        before.Contains(Project(hunk.Before, staged.Hunks, reverse: true))),
      reverse: false);

    // Build the unstage patch using the staged hunks to project positions.
    var unstage = BuildPatch(staged, hunk => before.Contains(hunk.Before) &&
      after.Contains(Project(hunk.After, unstaged.Hunks, reverse: false)), reverse: true);

    return new EditorChangeStageActions(
      stage is null ? null : ct => ApplyAsync(stage, reverse: false, ct),
      unstage is null ? null : ct => ApplyAsync(unstage, reverse: true, ct));

    /// <summary>Apply a patch to the Git index after validating that the file and index match the snapshot.</summary>
    /// <param name="patch">Unified diff text to apply.</param>
    /// <param name="reverse">Whether to apply the patch in reverse.</param>
    /// <param name="cancellationToken">A token to monitor for cancellation requests.</param>
    async Task ApplyAsync(string patch, bool reverse, CancellationToken cancellationToken)
    {
      var path = Path.Combine(Path.GetTempPath(), $"zero-stage-{Guid.NewGuid():N}.patch");
      try
      {
        await File.WriteAllTextAsync(path, patch, cancellationToken).ConfigureAwait(false);
        if (await ReadAsync(root, relative, filePath, savedText, cancellationToken).ConfigureAwait(false) != snapshot)
          throw new InvalidOperationException("The file or Git index changed. Reopen this change and try again.");

        List<string> arguments = ["apply", "--cached", "--unidiff-zero", "--whitespace=nowarn"];
        if (reverse)
          arguments.Add("--reverse");

        arguments.Add("--");
        arguments.Add(path);

        var result = await GitStatus.RunAsync(root, arguments, cancellationToken).ConfigureAwait(false);
        if (result.ExitCode != 0)
          throw new InvalidOperationException(result.Error);
      }
      finally
      {
        File.Delete(path);
      }
    }
  }

  /// <summary>
  ///   Builds unified diff text from the patch header and hunks selected by the predicate,
  ///   with optional reverse position mapping.
  /// </summary>
  /// <remarks>
  ///   Header lines starting with "old mode " and "new mode " are omitted. If the patch represents a
  ///   whole-file add/delete, all hunks must be selected or the result is <see langword="null"/>.
  /// </remarks>
  /// <param name="patch">Source patch containing header lines and hunks to format.</param>
  /// <param name="contains">Predicate that selects which hunks are included in the output.</param>
  /// <param name="reverse">Applies reverse-based line start and offset calculations when writing hunk headers.</param>
  /// <returns>
  ///   A formatted patch string when at least one hunk is selected and selection is valid
  ///   for whole-file changes; otherwise <see langword="null"/>.
  /// </returns>
  private static string? BuildPatch(Patch patch, Func<PatchHunk, bool> contains, bool reverse)
  {
    var result = new StringBuilder();
    var wholeFile = false;
    foreach (var line in patch.Header)
    {
      if (line.StartsWith("old mode ", StringComparison.Ordinal) || line.StartsWith("new mode ", StringComparison.Ordinal))
        continue;

      wholeFile |= line.StartsWith("new file mode ", StringComparison.Ordinal) ||
                   line.StartsWith("deleted file mode ", StringComparison.Ordinal);
      result.Append(line).Append('\n');
    }

    var shift = 0;
    var selected = 0;
    foreach (var hunk in patch.Hunks)
    {
      if (!contains(hunk))
        continue;

      var before = reverse ? hunk.After.Start + shift : hunk.Before.Start;
      var after = reverse ? hunk.After.Start : hunk.Before.Start + shift;

      result.Append(
        CultureInfo.InvariantCulture,
        $"@@ -{HeaderStart(before, hunk.Before.Count)},{hunk.Before.Count} +{HeaderStart(after, hunk.After.Count)},{hunk.After.Count} @@\n");

      result.Append(hunk.Body);

      shift += reverse
        ? hunk.Before.Count - hunk.After.Count
        : hunk.After.Count - hunk.Before.Count;

      selected++;
    }

    return selected == 0 || (wholeFile && selected != patch.Hunks.Count)
      ? null
      : result.ToString();
  }

  /// <summary>Creates a generated regular expression that matches unified diff hunk header lines.</summary>
  /// <remarks>
  ///   Uses named capture groups: before, beforeCount, after, and afterCount.
  ///   The pattern is evaluated with <see cref="RegexOptions.Multiline"/> and <see cref="RegexOptions.CultureInvariant"/>.
  /// </remarks>
  /// <returns>
  ///   A <see cref="Regex"/> that matches lines in the form <![CDATA[@@ -start[,count] +start[,count] @@]]> and captures line ranges
  ///   for the before and after sections.
  /// </returns>
  [GeneratedRegex(
    @"^@@ -(?<before>[0-9]+)(?:,(?<beforeCount>[0-9]+))? \+(?<after>[0-9]+)(?:,(?<afterCount>[0-9]+))? @@[^\n]*\n",
    RegexOptions.Multiline | RegexOptions.CultureInvariant)]
  private static partial Regex DiffHeaderRegex();

  /// <summary>Calculates the starting index of the header based on the item count.</summary>
  /// <param name="start">Base starting index.</param>
  /// <param name="count">Number of items.</param>
  /// <returns>The value of <c>start</c> when <c>count</c> is 0; otherwise, <c>start + 1</c>.</returns>
  private static int HeaderStart(int start, int count) =>
    count == 0 ? start : start + 1;

  /// <summary>Parses unified diff text into a <see cref="Patch"/> containing header lines and hunks.</summary>
  /// <remarks>Skips patches for symlink or submodule mode entries identified by mode values 120000 or160000.</remarks>
  /// <param name="text">Unified diff content to parse.</param>
  /// <returns>
  ///   A <see cref="Patch"/> built from the parsed header and hunk ranges,
  ///   or an empty patch when no hunks are found
  ///   or the patch represents unsupported mode changes.
  /// </returns>
  private static Patch Parse(string text)
  {
    var matches = HunkHeader.Matches(text);
    if (matches.Count == 0)
      return new Patch([], []);

    var header = text[..matches[0].Index].Split('\n', StringSplitOptions.RemoveEmptyEntries);

    // Skip patches for symlink or submodule mode entries identified by mode values 120000 or 160000.
    if (Array.Exists(header, line =>
      (line.StartsWith("index ", StringComparison.Ordinal) || line.Contains(" mode ", StringComparison.Ordinal)) &&
      (line.EndsWith(" 120000", StringComparison.Ordinal) || line.EndsWith(" 160000", StringComparison.Ordinal))))
      return new Patch([], []);

    // The last hunk extends to the end of the text, so use the next match index or text length as the end.
    var hunks = new List<PatchHunk>();
    for (var i = 0; i < matches.Count; i++)
    {
      var match = matches[i];
      var end = i + 1 < matches.Count ? matches[i + 1].Index : text.Length;
      hunks.Add(new PatchHunk(ReadRange(match, "before"), ReadRange(match, "after"), text[(match.Index + match.Length)..end]));
    }

    return new Patch(header, hunks);
  }

  private static LineRange Project(LineRange range, IReadOnlyList<PatchHunk> edits, bool reverse)
  {
    var start = ProjectBoundary(range.Start, atEnd: false);
    var end = range.Count == 0 ? start : ProjectBoundary(range.End, atEnd: true);
    return new LineRange(Math.Min(start, end), Math.Max(start, end));

    int ProjectBoundary(int index, bool atEnd)
    {
      var shift = 0;
      foreach (var edit in edits)
      {
        var from = reverse ? edit.After : edit.Before;
        var to = reverse ? edit.Before : edit.After;
        if (index < from.Start || (index == from.Start && atEnd))
          break;

        if (index < from.End)
          return index == from.Start || !atEnd ? to.Start : to.End;

        shift = to.End - from.End;
      }

      return index + shift;
    }
  }

  /// <summary>
  ///   Asynchronously reads Git snapshot data for a file, including HEAD content, staged diff,
  ///   and unstaged diff, when the current file content matches the provided saved text.
  /// </summary>
  /// <param name="root">Repository root path used to run Git commands.</param>
  /// <param name="relative">Path to the target file relative to the repository root.</param>
  /// <param name="filePath">Full file system path to the target file.</param>
  /// <param name="savedText">Expected current file content that must match before reading snapshot data.</param>
  /// <param name="token">Cancellation token for the asynchronous operation.</param>
  /// <returns>
  ///   A <see cref="Snapshot"/> containing HEAD content, staged diff output, and unstaged diff output
  ///   when all checks succeed; otherwise <see langword="null"/>.
  /// </returns>
  private static async Task<Snapshot?> ReadAsync(
    string root,
    string relative,
    string filePath,
    string savedText,
    CancellationToken token)
  {
    if (!File.Exists(filePath) || await File.ReadAllTextAsync(filePath, token).ConfigureAwait(false) != savedText)
      return null;

    // These commands read separate parts of the snapshot. GitStatus disables optional index writes.
    var readIndex = GitStatus.RunAsync(root, ["ls-files", "--unmerged", "-z", "--", relative], token);
    var readHead = GitStatus.RunAsync(root, ["show", "HEAD:" + relative], token);
    var readStaged = GitStatus.RunAsync(root, [.. DiffArguments, "--cached", "--", relative], token);
    var readUnstaged = GitStatus.RunAsync(root, [.. DiffArguments, "--", relative], token);
    var results = await Task.WhenAll(readIndex, readHead, readStaged, readUnstaged).ConfigureAwait(false);

    var index = results[0];     // Read index state to check for unmerged entries; may fail if the file is untracked.
    var head = results[1];      // Read HEAD content for the baseline state; may fail if the file is untracked.
    var staged = results[2];    // Read staged diff output; may be empty if no staged changes exist.
    var unstaged = results[3];  // Read unstaged diff output; may be empty if no unstaged changes exist.

    if (index.ExitCode != 0 || index.Output.Length > 0)
      return null;

    if (staged.ExitCode != 0 || unstaged.ExitCode != 0)
      return null;

    if (head.ExitCode != 0 && staged.Output.Length == 0 && unstaged.Output.Length == 0)
    {
      var untracked = await GitStatus
        .RunAsync(root, ["ls-files", "--others", "--exclude-standard", "-z", "--", relative], token)
        .ConfigureAwait(false);

      if (untracked.ExitCode != 0 || untracked.Output.Length == 0)
        return null;

      unstaged = await GitStatus
        .RunAsync(root, [.. DiffArguments, "--no-index", "--", "/dev/null", relative], token)
        .ConfigureAwait(false);

      if (unstaged.ExitCode != 1)
        return null;
    }

    return new Snapshot(head.ExitCode == 0 ? head.Output : string.Empty, staged.Output, unstaged.Output);
  }

  private static LineRange ReadRange(Match match, string name)
  {
    var start = int.Parse(match.Groups[name].Value, CultureInfo.InvariantCulture);
    var countGroup = match.Groups[name + "Count"];
    var count = countGroup.Success
      ? int.Parse(countGroup.Value, CultureInfo.InvariantCulture)
      : 1;

    if (count > 0)
      start--;

    return new LineRange(start, start + count);
  }

  /// <summary>Represents an immutable snapshot of baseline, staged, and unstaged content states.</summary>
  /// <param name="Baseline">Content for the baseline state.</param>
  /// <param name="Staged">Content for the staged state.</param>
  /// <param name="Unstaged">Content for the unstaged state.</param>
  private sealed record Snapshot(string Baseline, string Staged, string Unstaged);

  /// <summary>Represents a patch with its header lines and hunks.</summary>
  /// <param name="Header">Header lines that precede the first hunk.</param>
  /// <param name="Hunks">Hunks contained in the patch.</param>
  private sealed record Patch(string[] Header, List<PatchHunk> Hunks);

  /// <summary>Represents a patch hunk with line ranges before and after the change and the hunk content.</summary>
  /// <param name="Before">Line range in the original content before the change.</param>
  /// <param name="After">Line range in the updated content after the change.</param>
  /// <param name="Body">Raw hunk text containing the changed lines and context.</param>
  private sealed record PatchHunk(LineRange Before, LineRange After, string Body);

  /// <summary>Represents a contiguous range of lines defined by an inclusive start and an exclusive end.</summary>
  /// <remarks>This range uses half-open interval semantics: [Start, End).</remarks>
  /// <param name="Start">The inclusive start of the line range.</param>
  /// <param name="End">The exclusive end of the line range.</param>
  private readonly record struct LineRange(int Start, int End)
  {
    /// <summary>Gets the number of items in the range.</summary>
    public int Count => End - Start;

    /// <summary>Determines whether the specified line range is fully contained within the current range.</summary>
    /// <param name="range">The line range to test for containment.</param>
    /// <returns>
    ///   <see langword="true"/> if <paramref name="range"/> starts at or after the current
    ///   start and ends at or before the current end; otherwise, <see langword="false"/>.
    /// </returns>
    public bool Contains(LineRange range) => range.Start >= Start && range.End <= End;
  }
}
