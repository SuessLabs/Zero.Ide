// Copyright Xeno Innovations, Inc. 2026
// See the LICENSE file in the project root for more information.

using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using Zero.Ide.Extensibility.Projects;
using Zero.Ide.Services.Projects;
using Zero.Ide.Services.Workspace;

namespace Zero.Ide.Services.Editor;

/// <summary>Indexes immutable source snapshots on demand and reuses unchanged per-file token tables.</summary>
internal sealed class SymbolIndex
{
  private Dictionary<string, FileIndex> _cache = new(ProjectWorkspaceLoader.PathComparer);

  /// <summary>Indexes files belonging to the active language and resolves the caret against the current snapshot.</summary>
  /// <param name="scope">Project membership and open buffers captured on the dispatcher.</param>
  /// <param name="bindings">Language bindings registered by enabled add-ins.</param>
  /// <param name="active">Active file or unsaved tab key.</param>
  /// <param name="caret">Zero-based editor offset.</param>
  /// <param name="token">Cancellation for a superseded lookup.</param>
  internal SymbolLookup Lookup(TextSearch scope, ProjectBindings bindings, string active, int caret, CancellationToken token)
  {
    var current = scope.Open[active];
    var provider = bindings.Symbols(current.Path) ?? throw new InvalidOperationException("No symbol provider for this file.");
    var files = new Dictionary<string, FileIndex>(ProjectWorkspaceLoader.PathComparer);
    var selected = Index(active, current);
    var symbol = selected.At(caret);
    var skipped = 0;
    foreach (var path in scope.Candidates(token))
    {
      token.ThrowIfCancellationRequested();
      if (files.ContainsKey(path) || bindings.Symbols(path) != provider)
        continue;

      try
      {
        Index(path, scope.Open.GetValueOrDefault(path) ?? TextSearch.Read(path));
      }
      catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Text.DecoderFallbackException)
      {
        skipped++;
      }
    }

    _cache = files;
    return new SymbolLookup(provider, symbol, files.Values, skipped);

    FileIndex Index(string key, SearchSource source)
    {
      if (!_cache.TryGetValue(key, out var file) || file.Provider != provider || file.Source.Text != source.Text ||
          file.Source.Path != source.Path)
        file = new FileIndex(provider, source, token);
      else
        file.Source = source;

      files.Add(key, file);
      return file;
    }
  }

  /// <summary>Holds ordered symbol spans grouped by identifier for one file.</summary>
  internal sealed class FileIndex
  {
    private readonly Dictionary<string, List<SymbolOccurrence>> _names;

    /// <summary>Validates language-provided spans before exposing them to navigation or editing.</summary>
    /// <param name="provider">Binding responsible for parsing this document.</param>
    /// <param name="source">Exact text to index.</param>
    /// <param name="token">Cancellation requested by the caller.</param>
    internal FileIndex(ISymbolProvider provider, SearchSource source, CancellationToken token)
    {
      Provider = provider;
      Source = source;
      _names = new(provider.NameComparer);
      var end = 0;
      foreach (var item in provider.IndexSymbols(source.Path, source.Text))
      {
        token.ThrowIfCancellationRequested();
        if (item.Offset < end || string.IsNullOrEmpty(item.Name) || item.Offset > source.Text.Length - item.Name.Length ||
            !source.Text.AsSpan(item.Offset, item.Name.Length).SequenceEqual(item.Name))
          throw new InvalidDataException($"Invalid symbol span in {source.Path}.");

        end = item.Offset + item.Name.Length;
        if (!_names.TryGetValue(item.Name, out var list))
          _names.Add(item.Name, list = []);

        list.Add(item);
      }
    }

    internal ISymbolProvider Provider { get; }
    internal SearchSource Source { get; set; }

    /// <summary>Finds the identifier under the caret, including its trailing boundary.</summary>
    /// <param name="caret">Zero-based offset in this snapshot.</param>
    internal SymbolOccurrence At(int caret)
    {
      foreach (var group in _names.Values)
        foreach (var item in group)
          if (caret >= item.Offset && caret <= item.Offset + item.Name.Length)
            return item;

      throw new InvalidOperationException("Place the caret on a symbol.");
    }

    /// <summary>Returns occurrences in source order for the specified identifier.</summary>
    /// <param name="name">Identifier without language-specific delimiters.</param>
    internal IReadOnlyList<SymbolOccurrence> Named(string name) => _names.TryGetValue(name, out var list) ? list : [];
  }
}

/// <summary>Resolves a single identifier against a project snapshot using its language's scope and naming rules.</summary>
/// <param name="provider">Language binding for the active editor.</param>
/// <param name="symbol">Occurrence under the caret.</param>
/// <param name="files">Indexed files in the active scope.</param>
/// <param name="skipped">Number of matching files that could not be read.</param>
internal sealed class SymbolLookup(ISymbolProvider provider, SymbolOccurrence symbol, IEnumerable<SymbolIndex.FileIndex> files, int skipped)
{
  internal string Name => symbol.Name;
  internal int Skipped => skipped;

  /// <summary>Creates ordered result rows with one-based line and column numbers.</summary>
  /// <param name="definitionsOnly">Whether to omit references.</param>
  /// <param name="replacement">Optional validated name for a rename preview.</param>
  internal List<SearchHit> Hits(bool definitionsOnly, string? replacement)
  {
    var hits = new List<SearchHit>();
    foreach (var file in files)
    {
      var source = file.Source;
      var line = 1;
      var start = 0;
      var offset = 0;

      foreach (var item in file.Named(Name))
      {
        if (item.Kind != symbol.Kind || (definitionsOnly && !item.IsDefinition))
          continue;

        while (offset < item.Offset)
        {
          var c = source.Text[offset++];
          if (c is not ('\r' or '\n'))
            continue;

          if (c == '\r' && offset < item.Offset && source.Text[offset] == '\n')
            offset++;

          start = offset;
          line++;
        }

        hits.Add(new SearchHit(source, item.Offset, item.Name.Length, line, start, replacement));
      }
    }

    return hits;
  }

  /// <summary>Rejects incomplete, ambiguous, external or conflicting rename operations.</summary>
  /// <param name="replacement">Proposed identifier, or null before prompting.</param>
  internal void ValidateRename(string? replacement)
  {
    if (Skipped != 0)
      throw new InvalidOperationException("Some project files could not be indexed. Resolve them before renaming.");

    var definitions = 0;
    foreach (var file in files)
    {
      foreach (var item in file.Named(Name))
      {
        if (item.Kind != symbol.Kind)
          continue;

        if (!item.CanRename)
          throw new InvalidOperationException("This symbol is externally defined and cannot be renamed.");

        if (item.IsDefinition)
        {
          definitions++;
          if (replacement != null && !provider.IsValidRename(item, replacement))
            throw new InvalidOperationException("The new name is invalid or reserved by the language.");
        }
      }

      if (replacement != null && !provider.NameComparer.Equals(Name, replacement))
        foreach (var item in file.Named(replacement))
          if (item.Kind == symbol.Kind)
            throw new InvalidOperationException($"'{replacement}' is already in use.");
    }

    if (definitions != 1)
      throw new InvalidOperationException("Rename requires exactly one definition in the current scope.");
  }
}
