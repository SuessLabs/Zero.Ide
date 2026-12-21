// Copyright Xeno Innovations, Inc. 2026
// See the LICENSE file in the project root for more information.

using System;
using System.Collections.Generic;

namespace Zero.Ide.Controls;

internal sealed class EditorLineChanges
{
  private enum Change { Saved, Unsaved }

  private readonly Dictionary<int, Change> _lines = [];
  private readonly HashSet<int> _deletions = [];

  public bool IsSaved(int line) => _lines.TryGetValue(line, out var change) && change == Change.Saved;
  public bool IsUnsaved(int line) => _lines.TryGetValue(line, out var change) && change == Change.Unsaved;
  public bool HasDeletionBefore(int line) => _deletions.Contains(line);

  public static EditorLineChanges Compare(string baseline, string saved, string current)
  {
    var changes = new EditorLineChanges();
    if (baseline == current && saved == current)
      return changes;

    var lines = SplitLines(current);
    if (baseline != saved && baseline != current)
      changes.Mark(SplitLines(baseline), lines, EndsInNewLine(baseline) != EndsInNewLine(current), Change.Saved);
    if (saved != current)
      changes.Mark(SplitLines(saved), lines, EndsInNewLine(saved) != EndsInNewLine(current), Change.Unsaved);
    return changes;
  }

  private static bool EndsInNewLine(string text) => text.EndsWith('\n') || text.EndsWith('\r');

  private static string[] SplitLines(string text)
  {
    if (text.Length == 0)
      return [];

    var lines = text.ReplaceLineEndings("\n").Split('\n');
    return EndsInNewLine(text) ? lines[..^1] : lines;
  }

  private void Mark(string[] before, string[] after, bool finalNewLineChanged, Change change)
  {
    var start = 0;
    while (start < before.Length && start < after.Length && before[start] == after[start])
      start++;

    if (start == before.Length && start == after.Length)
    {
      if (finalNewLineChanged && start > 0)
        _lines[start] = change;
      return;
    }

    var oldEnd = before.Length;
    var newEnd = after.Length;
    while (oldEnd > start && newEnd > start && before[oldEnd - 1] == after[newEnd - 1])
    {
      oldEnd--;
      newEnd--;
    }

    var matches = FindMatches(before, after, start, oldEnd, newEnd);
    var oldLine = start;
    var newLine = start;
    for (var i = matches.Count - 1; i >= 0; i--)
    {
      var match = matches[i];
      MarkHunk(match.Before - oldLine, newLine, match.After, change);
      oldLine = match.Before + 1;
      newLine = match.After + 1;
    }

    MarkHunk(oldEnd - oldLine, newLine, newEnd, change);
  }

  private void MarkHunk(int removed, int start, int end, Change change)
  {
    for (var index = start; index < end; index++)
      _lines[index + 1] = change;
    if (removed > end - start)
      _deletions.Add(end + 1);
  }

  // Myers' shortest edit path. Trim the matching ends first and bound the search for
  // large rewrites. If it exceeds the budget, mark the remaining region as one hunk.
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
    for (var depth = 0; depth <= editLimit; depth++)
    {
      history.Add((int[])frontier.Clone());
      for (var diagonal = -depth; diagonal <= depth; diagonal += 2)
      {
        var previous = PreviousDiagonal(frontier, origin, depth, diagonal);
        var oldIndex = frontier[origin + previous] + (previous < diagonal ? 1 : 0);
        var newIndex = oldIndex - diagonal;
        while (oldIndex < oldLength && newIndex < newLength && before[start + oldIndex] == after[start + newIndex])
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

  private static int PreviousDiagonal(int[] frontier, int origin, int depth, int diagonal) =>
    diagonal == -depth || (diagonal != depth && frontier[origin + diagonal - 1] < frontier[origin + diagonal + 1])
      ? diagonal + 1 : diagonal - 1;
}
