// Copyright Xeno Innovations, Inc. 2026
// See the LICENSE file in the project root for more information.

using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Enumeration;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using Zero.Ide.Services.Workspace;

namespace Zero.Ide.Services.Editor;

/// <summary>Identifies the sources used by the shared search tool.</summary>
public enum SearchScope
{
  /// <summary>Searches the active editor buffer, including unsaved changes.</summary>
  CurrentDocument,

  /// <summary>Searches all open editor buffers, including untitled documents.</summary>
  OpenDocuments,

  /// <summary>Searches the selected project, falling back to the active file's project or the startup project.</summary>
  CurrentProject,

  /// <summary>Searches the entire open solution, standalone project or workspace folder.</summary>
  Workspace,

  /// <summary>Searches the physical folder selected in Solution Explorer and its subfolders.</summary>
  SelectedFolder,
}

/// <summary>Captures a query so changing the dialog cannot change an in-flight search.</summary>
/// <param name="Text">Literal text or regular expression.</param>
/// <param name="Replacement">Replacement pattern, or null for search only.</param>
/// <param name="CaseSensitive">Whether case must match.</param>
/// <param name="WholeWords">Require word boundaries around the expression.</param>
/// <param name="UseRegex">Interpret the pattern and replacement as regular expressions.</param>
/// <param name="Mask">Semicolon-separated file name patterns.</param>
internal sealed record SearchQuery(string Text, string? Replacement, bool CaseSensitive, bool WholeWords, bool UseRegex, string Mask)
{
  /// <summary>Creates a time-limited matcher for this query.</summary>
  internal Regex Matcher()
  {
    if (Text.Length == 0)
      throw new ArgumentException("Enter text to find.");

    var pattern = UseRegex ? Text : Regex.Escape(Text);
    if (WholeWords)
      pattern = @"(?<!\w)(?:" + pattern + @")(?!\w)";

    var options = RegexOptions.CultureInvariant | RegexOptions.Multiline;
    if (!CaseSensitive)
      options |= RegexOptions.IgnoreCase;

    return new Regex(pattern, options, TimeSpan.FromMilliseconds(500));
  }

  /// <summary>Expands capture references only for regular expression searches.</summary>
  /// <param name="match">The occurrence being replaced.</param>
  internal string? Expand(Match match) => UseRegex && Replacement != null ? match.Result(Replacement) : Replacement;
}

/// <summary>Stores an immutable editor snapshot or the disk contents used for a preview.</summary>
/// <param name="Path">Absolute path or untitled document name.</param>
/// <param name="TabId">Original open tab identifier, if any.</param>
/// <param name="Text">Snapshot used for matching and detecting stale replacements.</param>
/// <param name="Encoding">Original disk encoding for unopened documents.</param>
/// <param name="Hash">Original disk contents digest for guarded writes.</param>
internal sealed record SearchSource(string Path, string? TabId, string Text, Encoding? Encoding = null, byte[]? Hash = null);

/// <summary>Represents a navigable occurrence and optional replacement preview.</summary>
public sealed class SearchHit
{
  /// <summary>Creates a result with a bounded line excerpt.</summary>
  /// <param name="source">Original source snapshot.</param>
  /// <param name="match">Occurrence, or null for Go To File.</param>
  /// <param name="line">One-based line number.</param>
  /// <param name="start">Offset of the line start.</param>
  /// <param name="replacement">Expanded replacement text, if previewing edits.</param>
  internal SearchHit(SearchSource source, Match? match, int line, int start, string? replacement)
    : this(source, match?.Index ?? 0, match?.Length ?? 0, line, start, replacement, match == null)
  {
  }

  /// <summary>Creates a navigable span for a search or language-provided occurrence.</summary>
  /// <param name="source">Indexed document snapshot.</param>
  /// <param name="offset">Zero-based start of the span.</param>
  /// <param name="length">Number of characters to select.</param>
  /// <param name="line">One-based line number.</param>
  /// <param name="start">Offset of the line start.</param>
  /// <param name="replacement">Proposed edit, or null for navigation.</param>
  /// <param name="isFile">Whether this result represents a whole file.</param>
  internal SearchHit(SearchSource source, int offset, int length, int line, int start, string? replacement, bool isFile = false)
  {
    Source = source;
    IsFile = isFile;
    Offset = offset;
    Length = length;
    Line = line;
    Column = Offset - start + 1;
    Replacement = replacement;

    var left = Math.Max(start, Offset - 70);
    var excerpt = source.Text.AsSpan(left, Math.Min(220, source.Text.Length - left));
    var end = excerpt.IndexOfAny('\r', '\n');

    Preview = isFile ? Path : replacement is null
      ? (end < 0 ? excerpt : excerpt[..end]).Trim().ToString()
      : $"{source.Text.Substring(offset, length)}  →  {replacement}";
  }

  public int Column { get; }
  public string FileName => System.IO.Path.GetFileName(Path);
  public int Line { get; }
  public string Path => Source.Path;
  public string Preview { get; }
  public string? Replacement { get; }
  internal bool IsFile { get; }
  internal int Length { get; }
  internal int Offset { get; }
  internal SearchSource Source { get; }
}

/// <summary>Collects candidate paths on the UI thread and searches their snapshots on a worker.</summary>
internal sealed class TextSearch
{
  internal readonly List<(string Path, ProjectItems? Items)> Folders = [];
  internal readonly Dictionary<string, SearchSource> Open = new(ProjectWorkspaceLoader.PathComparer);
  internal readonly HashSet<string> Paths = new(ProjectWorkspaceLoader.PathComparer);
  private const int Limit = 10000;
  private const int MaxBytes = 16 * 1024 * 1024;
  internal int Skipped { get; private set; }
  internal bool Truncated { get; private set; }

  /// <summary>Reads a bounded text file, rejecting binary content and invalid encodings.</summary>
  /// <param name="path">Local file found in the requested scope.</param>
  internal static SearchSource Read(string path)
  {
    if (new FileInfo(path).Length > MaxBytes)
      throw new IOException("File exceeds the search limit.");

    var bytes = File.ReadAllBytes(path);
    using var reader = new StreamReader(new MemoryStream(bytes), new UTF8Encoding(false, true));
    var text = reader.ReadToEnd();

    if (text.Contains('\0') || reader.CurrentEncoding.GetByteCount(text) + reader.CurrentEncoding.GetPreamble().Length != bytes.Length)
      throw new IOException("Binary file or unsupported encoding.");

    return new SearchSource(path, null, text, reader.CurrentEncoding, SHA256.HashData(bytes));
  }

  /// <summary>Yields each scope member once, including files in unexpanded folder nodes.</summary>
  /// <param name="token">Cancellation during folder traversal.</param>
  internal IEnumerable<string> Candidates(CancellationToken token)
  {
    foreach (var path in Paths)
    {
      if (Open.ContainsKey(path) || !Path.IsPathFullyQualified(path) || !File.Exists(path))
      {
        yield return path;
        continue;
      }

      if (Path.GetFileName(path) != ".git" && !File.GetAttributes(path).HasFlag(FileAttributes.ReparsePoint))
        yield return path;
    }

    var options = new EnumerationOptions
    {
      IgnoreInaccessible = true,
      AttributesToSkip = FileAttributes.ReparsePoint | FileAttributes.System | FileAttributes.Hidden,
    };

    foreach (var (folder, items) in Folders)
    {
      var pending = new Stack<DirectoryInfo>();
      pending.Push(new DirectoryInfo(folder));
      while (pending.TryPop(out var directory))
      {
        token.ThrowIfCancellationRequested();
        foreach (var entry in directory.EnumerateFileSystemInfos("*", options))
        {
          token.ThrowIfCancellationRequested();
          if (entry.Name is ".git" or ".zeroide" or ".vs" or WorkspaceStateStore.CacheFolder || items?.Excludes(entry.FullName) == true)
            continue;

          if (entry is DirectoryInfo child)
            pending.Push(child);
          else if (items?.Includes(entry.FullName) != false && Paths.Add(entry.FullName))
            yield return entry.FullName;
        }
      }
    }
  }

  /// <summary>Finds occurrences without accessing live editor controls or following directory links.</summary>
  /// <param name="query">Search options captured on submission.</param>
  /// <param name="namesOnly">Match filenames instead of reading file contents.</param>
  /// <param name="token">Cancellation requested by Stop or a newer search.</param>
  internal List<SearchHit> Run(SearchQuery query, bool namesOnly, CancellationToken token)
  {
    var matcher = namesOnly ? null : query.Matcher();
    var masks = query.Mask.Split([';', ','], StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
    var results = new List<SearchHit>();
    long retained = 0;

    foreach (var path in Candidates(token))
    {
      token.ThrowIfCancellationRequested();
      var name = Path.GetFileName(Open.TryGetValue(path, out var open) ? open.Path : path);
      if (namesOnly)
      {
        if (name.Contains(query.Text, StringComparison.OrdinalIgnoreCase))
        {
          if (results.Count == Limit)
          {
            Truncated = true;
            break;
          }

          results.Add(new SearchHit(open ?? new SearchSource(path, null, ""), null, 1, 0, null));
        }

        continue;
      }

      if (masks.Length > 0 && !Array.Exists(masks, mask => mask == "*.*" || FileSystemName.MatchesSimpleExpression(mask, name)))
        continue;

      SearchSource source;
      try
      {
        source = open ?? Read(path);
      }
      catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or DecoderFallbackException)
      {
        Skipped++;
        continue;
      }

      var line = 1;
      var start = 0;
      var cursor = 0;

      foreach (Match match in matcher!.Matches(source.Text))
      {
        token.ThrowIfCancellationRequested();
        if (results.Count == 0 || !ReferenceEquals(results[^1].Source, source))
          retained += source.Text.Length;

        var replacement = query.Expand(match);
        retained += replacement?.Length ?? 0;
        if (results.Count == Limit || retained > 64 * 1024 * 1024)
        {
          Truncated = true;
          return results;
        }

        while (cursor < match.Index)
        {
          var ch = source.Text[cursor++];
          if (ch == '\n' || (ch == '\r' && (cursor == source.Text.Length || source.Text[cursor] != '\n')))
          {
            line++;
            start = cursor;
          }
        }

        results.Add(new SearchHit(source, match, line, start, replacement));
      }
    }

    return results;
  }
}
