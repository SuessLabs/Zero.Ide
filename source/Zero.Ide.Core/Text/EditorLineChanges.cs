// Copyright Xeno Innovations, Inc. 2026
// See the LICENSE file in the project root for more information.

using System;
using System.Collections.Generic;
using Zero.Ide.Extensibility.Editor;

namespace Zero.Ide.Core.Text;

/// <summary>
///   Represents line-level differences between baseline, saved, and current editor text, including insertions,
///   replacements, and deletions.
/// </summary>
/// <remarks>
///   Create an instance with Compare to classify changes as saved or unsaved and to account for
///   line-position shifts caused by unsaved edits. Supports per-line lookup for current-line changes and deletion markers
///   at line boundaries.
/// </remarks>
internal sealed class EditorLineChanges
{
  private readonly Dictionary<int, EditorChange> _deletions = [];
  private readonly Dictionary<int, EditorChange> _lines = [];

  public static EditorLineChanges Compare(string baseline, string saved, string current)
  {
    var changes = new EditorLineChanges();
    if (baseline == current && saved == current)
      return changes;

    var currentLines = new LineSnapshot(current);
    var savedLines = saved == current ? currentLines : new LineSnapshot(saved);
    var unsavedHunks = FindHunks(savedLines, currentLines);

    if (baseline != saved)
    {
      var original = new LineSnapshot(baseline);
      var savedHunks = FindHunks(original, savedLines);
      changes.MarkSavedHunks(original, savedLines, currentLines, savedHunks, unsavedHunks);
    }

    foreach (var hunk in unsavedHunks)
      changes.Mark(savedLines, currentLines, hunk, isUnsaved: true);

    return changes;
  }

  /// <summary>Gets the recorded change for the specified line from the deletion set or the line-change set.</summary>
  /// <param name="line">The line number to look up.</param>
  /// <param name="deletion"><see langword="true"/> to look up a deletion change; otherwise, looks up a line change.</param>
  /// <returns>The matching <see cref="EditorChange"/> for the specified line, or <see langword="null"/> if no change is recorded.</returns>
  public EditorChange? GetChange(int line, bool deletion) =>
    (deletion ? _deletions : _lines).GetValueOrDefault(line);

  public bool HasDeletionBefore(int line) => _deletions.ContainsKey(line);

  public bool IsSaved(int line) => GetChange(line, deletion: false) is { IsUnsaved: false };

  public bool IsUnsaved(int line) => GetChange(line, deletion: false) is { IsUnsaved: true };

  /// <summary>Finds the differing line ranges between two snapshots and returns them as hunks.</summary>
  /// <param name="before">Snapshot representing the original lines.</param>
  /// <param name="after">Snapshot representing the updated lines.</param>
  /// <returns>
  ///   A list of hunks that describe the changed ranges between the snapshots, including a
  ///   final-newline-only change when applicable.
  /// </returns>
  private static List<Hunk> FindHunks(LineSnapshot before, LineSnapshot after)
  {
    var hunks = new List<Hunk>();
    if (ReferenceEquals(before, after))
      return hunks;

    // Trim matching lines from the start of both snapshots.
    var start = 0;
    while (start < before.Lines.Length && start < after.Lines.Length && before.Lines[start] == after.Lines[start])
      start++;

    if (start == before.Lines.Length && start == after.Lines.Length)
    {
      if (before.HasFinalNewLine != after.HasFinalNewLine && start > 0)
        hunks.Add(new Hunk(start - 1, start, start - 1, start));

      return hunks;
    }

    var oldEnd = before.Lines.Length;
    var newEnd = after.Lines.Length;

    // Trim matching lines from the end of both snapshots.
    while (oldEnd > start && newEnd > start && before.Lines[oldEnd - 1] == after.Lines[newEnd - 1])
    {
      oldEnd--;
      newEnd--;
    }

    var matches = FindMatches(before.Lines, after.Lines, start, oldEnd, newEnd);
    var oldLine = start;
    var newLine = start;

    // Walk backward through the matching pairs to identify the changed ranges between them.
    for (var i = matches.Count - 1; i >= 0; i--)
    {
      var match = matches[i];
      if (match.Before != oldLine || match.After != newLine)
        hunks.Add(new Hunk(oldLine, match.Before, newLine, match.After));

      oldLine = match.Before + 1;
      newLine = match.After + 1;
    }

    if (oldEnd != oldLine || newEnd != newLine)
      hunks.Add(new Hunk(oldLine, oldEnd, newLine, newEnd));

    if (newEnd < after.Lines.Length && before.HasFinalNewLine != after.HasFinalNewLine)
      hunks.Add(new Hunk(before.Lines.Length - 1, before.Lines.Length, after.Lines.Length - 1, after.Lines.Length));

    return hunks;
  }

  /// <summary>
  ///   Finds matching line index pairs between two ranges using a bounded shortest-edit-path search.
  /// </summary>
  /// <remarks>
  ///   Uses Myers' shortest edit path with a fixed edit budget.
  ///   Trim the matching ends first and bound the search for large rewrites.
  ///   Returns an empty list when either range is empty, when the range length difference exceeds
  ///   the budget (512 lines), or when no path is found within the budget.
  ///   If it exceeds the budget, mark the remaining region as one hunk.
  /// </remarks>
  /// <param name="before">Source sequence representing the original content.</param>
  /// <param name="after">Source sequence representing the updated content.</param>
  /// <param name="start">Zero-based start index of the compared range in both sequences.</param>
  /// <param name="oldEnd">Exclusive end index of the compared range in the original sequence.</param>
  /// <param name="newEnd">Exclusive end index of the compared range in the updated sequence.</param>
  /// <returns>A list of index pairs where equal elements match between the original and updated ranges.</returns>
  private static List<(int Before, int After)> FindMatches(string[] before, string[] after, int start, int oldEnd, int newEnd)
  {
    List<(int Before, int After)> matches = [];
    var oldLength = oldEnd - start;
    var newLength = newEnd - start;
    const int editLimit = 512;

    if (oldLength == 0 || newLength == 0 || Math.Abs(oldLength - newLength) > editLimit)
      return matches;

    var origin = editLimit + 1;
    var frontier = new int[2 * origin + 1];
    var history = new List<int[]>();

    // Walk through the edit graph, exploring diagonals from -depth to depth at each depth level.
    for (var depth = 0; depth <= editLimit; depth++)
    {
      // Save the current frontier for backtracking to find the matching pairs later.
      history.Add((int[])frontier.Clone());

      // Explore each diagonal at the current depth, extending the farthest-reaching positions along each diagonal.
      for (var diagonal = -depth; diagonal <= depth; diagonal += 2)
      {
        var previous = PreviousDiagonal(frontier, origin, depth, diagonal);
        var oldIndex = frontier[origin + previous] + (previous < diagonal ? 1 : 0);
        var newIndex = oldIndex - diagonal;

        // Extend the farthest-reaching position along the diagonal while the elements match in both sequences.
        while (oldIndex < oldLength &&
               newIndex < newLength &&
               before[start + oldIndex] == after[start + newIndex])
        {
          oldIndex++;
          newIndex++;
        }

        frontier[origin + diagonal] = oldIndex;
        if (oldIndex < oldLength || newIndex < newLength)
          continue;

        // Walk back through the saved edit frontier, keeping the diagonal (matching) steps.
        for (var step = depth; step >= 0; step--)
        {
          diagonal = oldIndex - newIndex;
          previous = PreviousDiagonal(history[step], origin, step, diagonal);
          var oldPrevious = history[step][origin + previous];
          var newPrevious = oldPrevious - previous;

          while (oldIndex > oldPrevious && newIndex > newPrevious)
            matches.Add((start + --oldIndex, start + --newIndex));

          oldIndex = oldPrevious;
          newIndex = newPrevious;
        }

        return matches;
      }
    }

    return matches;
  }

  /// <summary>Selects the diagonal to use for the previous step at the current search depth.</summary>
  /// <param name="frontier">Array of farthest-reaching positions indexed by diagonal offset from <paramref name="origin"/>.</param>
  /// <param name="origin">Base index in <paramref name="frontier"/> that represents diagonal zero.</param>
  /// <param name="depth">Current search depth that defines the valid diagonal range from -depth to depth.</param>
  /// <param name="diagonal">Current diagonal being evaluated.</param>
  /// <returns>
  ///   The adjacent diagonal to follow: <c>diagonal + 1</c> when moving down, otherwise <c>diagonal - 1</c> when moving right.
  /// </returns>
  private static int PreviousDiagonal(int[] frontier, int origin, int depth, int diagonal) =>
    (diagonal == -depth) || (diagonal != depth && frontier[origin + diagonal - 1] < frontier[origin + diagonal + 1])
      ? diagonal + 1
      : diagonal - 1;

  /// <summary>
  ///   Records a line-range change for a diff hunk by computing replacement text from the
  ///   original snapshot and mapping it to the updated snapshot.
  /// </summary>
  /// <remarks>
  ///   Handles end-of-file boundary cases and newline normalization before creating a change record.
  ///   Skips recording when the computed replacement already matches the target text.
  /// </remarks>
  /// <param name="before">Snapshot representing the original text state used as the source for replacement content.</param>
  /// <param name="after">Snapshot representing the updated text state used to locate and validate the target range.</param>
  /// <param name="hunk">Diff segment that defines the old and new line ranges to process.</param>
  /// <param name="isUnsaved">Indicates whether the recorded change originates from unsaved edits.</param>
  /// <param name="savedRange">The range before projection into the unsaved editor buffer.</param>
  private void Mark(LineSnapshot before, LineSnapshot after, Hunk hunk, bool isUnsaved, EditorChangeRange? savedRange = null)
  {
    var oldOffset = before.Offsets[hunk.OldStart];
    var newOffset = after.Offsets[hunk.NewStart];

    // An insertion or deletion at EOF can also add or remove the separator on
    // the preceding line. Include it in the edit without replacing that line.
    if (hunk.OldEnd == before.Lines.Length && hunk.NewEnd == after.Lines.Length &&
        hunk.OldStart > 0 && hunk.NewStart > 0)
    {
      oldOffset = before.EndOfLine(hunk.OldStart - 1);
      newOffset = after.EndOfLine(hunk.NewStart - 1);
    }

    var oldText = before.Text[oldOffset..before.Offsets[hunk.OldEnd]];
    var newText = after.Text[newOffset..after.Offsets[hunk.NewEnd]];
    var delimiter = after.NewLine ?? before.NewLine;
    var replacement = delimiter is not null
      ? oldText.Replace("\r\n", "\n", StringComparison.Ordinal)
               .Replace('\r', '\n')
               .Replace("\n", delimiter, StringComparison.Ordinal)
      : oldText;

    // A saved range can move away from EOF when an unsaved line is appended.
    if (hunk.NewEnd < after.Lines.Length &&
        replacement.Length > 0 &&
        !replacement.EndsWith('\n') &&
        !replacement.EndsWith('\r'))
    {
      replacement += delimiter ?? Environment.NewLine;
    }

    if (replacement == newText)
      return;

    var previewBefore = before.Text[before.Offsets[hunk.OldStart]..before.Offsets[hunk.OldEnd]];
    var previewAfter = after.Text[after.Offsets[hunk.NewStart]..after.Offsets[hunk.NewEnd]];
    var change = new EditorChange(newOffset, newText.Length, replacement, previewBefore, previewAfter, isUnsaved, savedRange);

    for (var index = hunk.NewStart; index < hunk.NewEnd; index++)
      _lines[index + 1] = change;

    if (hunk.OldEnd - hunk.OldStart > hunk.NewEnd - hunk.NewStart)
      _deletions[hunk.NewEnd + 1] = change;
  }

  /// <summary>Marks saved hunks against the current snapshot by remapping saved line ranges around unsaved edits.</summary>
  /// <remarks>
  ///   Unchanged saved lines are mapped directly to current positions. Saved lines affected by unsaved
  ///   hunks are skipped or split so only valid mapped segments are marked.
  /// </remarks>
  /// <param name="original">Original baseline snapshot used to compute and apply markings.</param>
  /// <param name="saved">Snapshot representing the saved file state before unsaved edits.</param>
  /// <param name="current">Current snapshot where saved hunks are marked.</param>
  /// <param name="savedHunks">Collection of hunks from the original to the saved state to mark as saved.</param>
  /// <param name="unsavedHunks">Collection of hunks from the saved to the current state used to remap saved line positions.</param>
  private void MarkSavedHunks(
    LineSnapshot original,
    LineSnapshot saved,
    LineSnapshot current,
    List<Hunk> savedHunks,
    List<Hunk> unsavedHunks)
  {
    if (unsavedHunks.Count == 0)
    {
      foreach (var hunk in savedHunks)
        Mark(original, current, hunk, isUnsaved: false,
          new EditorChangeRange(hunk.OldStart, hunk.OldEnd, hunk.NewStart, hunk.NewEnd));

      return;
    }

    // Map untouched saved lines to their current positions. A changed saved line
    // is represented by its unsaved hunk until the user saves or reverts it.
    var mappedLines = new int[saved.Lines.Length];
    var boundaries = new int[mappedLines.Length + 1];
    var savedIndex = 0;
    var currentIndex = 0;

    foreach (var unsaved in unsavedHunks)
    {
      MapUnchanged(unsaved.OldStart);

      while (savedIndex < unsaved.OldEnd)
      {
        boundaries[savedIndex] = unsaved.NewStart;
        mappedLines[savedIndex++] = -1;
      }

      currentIndex = unsaved.NewEnd;
    }

    MapUnchanged(mappedLines.Length);
    boundaries[savedIndex] = currentIndex;

    foreach (var hunk in savedHunks)
    {
      var start = hunk.NewStart;
      var pairedOldEnd = Math.Min(hunk.OldEnd, hunk.OldStart + hunk.NewEnd - start);

      while (start < hunk.NewEnd)
      {
        var mapped = mappedLines[start];
        if (mapped < 0)
        {
          start++;
          continue;
        }

        var end = start + 1;
        while (end < hunk.NewEnd && mappedLines[end] == mapped + end - start)
          end++;

        var oldStart = Math.Min(pairedOldEnd, hunk.OldStart + start - hunk.NewStart);
        var oldEnd = Math.Min(pairedOldEnd, hunk.OldStart + end - hunk.NewStart);
        var mappedEnd = mapped + end - start;

        if (end == hunk.NewEnd && mappedEnd == boundaries[end])
          oldEnd = hunk.OldEnd;

        Mark(original, current, new Hunk(oldStart, oldEnd, mapped, mappedEnd), isUnsaved: false,
          new EditorChangeRange(oldStart, oldEnd, start, end));
        if (oldEnd == hunk.OldEnd)
          pairedOldEnd = oldEnd;

        start = end;
      }

      if (pairedOldEnd < hunk.OldEnd)
      {
        var boundary = boundaries[hunk.NewEnd];
        Mark(original, current, new Hunk(pairedOldEnd, hunk.OldEnd, boundary, boundary), isUnsaved: false,
          new EditorChangeRange(pairedOldEnd, hunk.OldEnd, hunk.NewEnd, hunk.NewEnd));
      }
    }

    void MapUnchanged(int until)
    {
      while (savedIndex < until)
      {
        boundaries[savedIndex] = currentIndex;
        mappedLines[savedIndex++] = currentIndex++;
      }
    }
  }

  private readonly record struct Hunk(int OldStart, int OldEnd, int NewStart, int NewEnd);

  /// <summary>Represents an immutable snapshot of text with lines and their starting character offsets.</summary>
  /// <remarks>
  ///   Captures the original text, stores each line without its line terminator, records the first detected newline sequence,
  ///   indicates whether the text ends with a newline, and enables efficient end-of-line index lookup.
  /// </remarks>
  private sealed class LineSnapshot
  {
    public LineSnapshot(string text)
    {
      Text = text;
      var lines = new List<string>();
      var offsets = new List<int> { 0 };
      var start = 0;

      // Split the text into lines, capturing the first newline sequence as the canonical line terminator.
      while (start < text.Length)
      {
        var end = text.AsSpan(start).IndexOfAny('\r', '\n');
        end = end < 0 ? text.Length : start + end;
        lines.Add(text[start..end]);
        start = end;

        // Capture the first newline sequence as the canonical line terminator for this snapshot.
        if (end < text.Length)
        {
          start += text[end] == '\r' && end + 1 < text.Length && text[end + 1] == '\n' ? 2 : 1;
          NewLine ??= text[end..start];
        }

        offsets.Add(start);
      }

      Lines = lines.ToArray();
      Offsets = offsets.ToArray();
    }

    public bool HasFinalNewLine => Text.EndsWith('\n') || Text.EndsWith('\r');

    public string[] Lines { get; }

    public string? NewLine { get; }

    public int[] Offsets { get; }

    public string Text { get; }

    public int EndOfLine(int index) => Offsets[index] + Lines[index].Length;
  }
}

internal sealed record EditorChange(
  int Offset, int Length, string Replacement, string Before, string After, bool IsUnsaved, EditorChangeRange? SavedRange);
