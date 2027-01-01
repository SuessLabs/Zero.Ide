// Copyright Xeno Innovations, Inc. 2026
// See the LICENSE file in the project root for more information.

using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Threading.Tasks;
using Prism.Commands;
using Zero.Ide.Docking;
using Zero.Ide.Models;
using Zero.Ide.Services.Editor;
using static Zero.Ide.Services.Workspace.ProjectWorkspaceLoader;

namespace Zero.Ide.ViewModels;

/// <summary>Captures search scopes and unsaved buffers, opens matches and applies reviewed replacements to editor tabs and closed files.</summary>
public partial class MainWindowViewModel
{
  /// <summary>Gets the command that restores the results tab.</summary>
  public DelegateCommand CmdFindResults { get; }

  /// <summary>Gets the bottom results tab.</summary>
  public FindResultsViewModel FindResults { get; }

  /// <summary>Gets the shared search and navigation tool.</summary>
  public SearchViewModel Search { get; }

  /// <summary>Applies a reviewed snapshot once, preserving undo for tabs and guarded writes for closed files.</summary>
  /// <param name="hits">Preview rows grouped in source and offset order.</param>
  internal async Task ApplyReplacementsAsync(IReadOnlyList<SearchHit> hits)
  {
    if (IsBusy || IsDebugging)
    {
      FindResults.Summary = "Finish the current operation or debugging before applying changes.";
      return;
    }

    IsBusy = true;
    FindResults.CanApply = false;
    var count = 0;

    try
    {
      // Reject stale previews before editing the first file. Each write also rechecks its own snapshot.
      SearchSource? previous = null;
      foreach (var hit in hits)
      {
        var source = hit.Source;
        if (source == previous)
          continue;

        previous = source;

        // An open tab may contain unsaved edits, so validate the preview against its live buffer.
        if (FindSearchTab(source) is { } open)
        {
          // Reject edits if the tab became read-only, its text changed or it was saved under a different path.
          if (open.Editor.IsDebugReadOnly ||
              open.Editor.Text != source.Text ||
              (Path.IsPathFullyQualified(source.Path) && !PathComparer.Equals(source.Path, open.Editor.LocalFilePath)))
          {
            throw new IOException($"Changed or read-only file: {source.Path}. Search again.");
          }
        }
        // For a closed file, require a matching disk hash and check that the file is still writable.
        else if (source.Hash == null ||
          await EditorFile.ReadHashAsync(source.Path) is not { } hash ||
                 !hash.AsSpan().SequenceEqual(source.Hash) ||
                 File.GetAttributes(source.Path).HasFlag(FileAttributes.ReadOnly))
        {
          throw new IOException($"Changed or read-only file: {source.Path}. Search again.");
        }
      }

      // Apply each file's replacements in one undo group for an open tab or one disk write for a closed file.
      while (count < hits.Count)
      {
        var source = hits[count].Source;
        var end = count + 1;

        // Advance to the first hit outside this file so [count, end) contains all its edits.
        while (end < hits.Count && hits[end].Source == source)
          end++;

        if (FindSearchTab(source) is { } tab)
        {
          if (tab.Editor.IsDebugReadOnly || tab.Editor.Text != source.Text ||
              (Path.IsPathFullyQualified(source.Path) && !PathComparer.Equals(source.Path, tab.Editor.LocalFilePath)))
            throw new IOException($"Changed or read-only file: {source.Path}. Search again.");

          using (tab.Editor.Document.RunUpdate())
            for (var i = end - 1; i >= count; i--)
              tab.Editor.Document.Replace(hits[i].Offset, hits[i].Length, hits[i].Replacement!);
        }
        else
        {
          if (source.Encoding == null || source.Hash == null)
            throw new IOException($"The tab for {source.Path} was closed. Search again.");

          var text = new StringBuilder(source.Text.Length);
          var offset = 0;
          for (var i = count; i < end; i++)
          {
            var hit = hits[i];
            text.Append(source.Text, offset, hit.Offset - offset).Append(hit.Replacement);
            offset = hit.Offset + hit.Length;
          }

          text.Append(source.Text, offset, source.Text.Length - offset);
          await EditorFile.WriteAsync(source.Path, text.ToString(), source.Encoding, source.Hash);
        }

        count = end;
      }

      FindResults.Show([], $"Replaced {count} matches. Save open tabs to keep their changes.", false);
    }
    catch (Exception ex)
    {
      FindResults.Summary = $"Applied {count} replacements before stopping. {ex.Message}";
    }
    finally
    {
      IsBusy = false;
    }
  }

  /// <summary>Captures unsaved buffers and workspace membership before background enumeration.</summary>
  /// <param name="scope">The requested document set.</param>
  internal TextSearch CaptureSearch(SearchScope scope)
  {
    var search = new TextSearch();
    foreach (var tab in Documents)
    {
      if (scope == SearchScope.CurrentDocument && tab != ActiveDocument)
        continue;

      var key = tab.Editor.LocalFilePath ?? tab.Id!;
      search.Open[key] = new SearchSource(tab.Editor.LocalFilePath ?? tab.Editor.FileName, tab.Id, tab.Editor.Text);
      if (scope is SearchScope.CurrentDocument or SearchScope.OpenDocuments)
        search.Paths.Add(key);
    }

    if (scope is SearchScope.CurrentDocument or SearchScope.OpenDocuments)
      return search;

    var selected = SolutionExplorer.SelectedNode;
    if (scope == SearchScope.SelectedFolder)
    {
      if (selected is not { IsDirectory: true, IsProject: false, IsSolution: false })
        throw new InvalidOperationException("Select a folder in Solution Explorer.");

      if (!Directory.Exists(selected.Path))
        throw new InvalidOperationException("Select a physical folder in Solution Explorer.");

      search.Folders.Add((selected.Path, selected.ProjectRoot?.Items));
      return search;
    }

    if (SolutionExplorer.Roots.Count == 0)
      throw new InvalidOperationException("Open a folder, project or solution first.");

    var root = SolutionExplorer.Roots[0];
    if (scope == SearchScope.CurrentProject)
    {
      var project = selected == null ? null : selected.ProjectOwner ?? SolutionExplorer.FindProject(selected);
      project ??= FindSearchProject(root);

      if (project is null)
        throw new InvalidOperationException("Select a project in Solution Explorer.");

      root = project;
    }

    if (root.IsProject || root.IsSolution)
      CollectProjectPaths(root, search);
    else
      search.Folders.Add((root.Path, null));

    return search;
  }

  /// <summary>Activates an existing tab or loads the result and selects the matched span.</summary>
  /// <param name="hit">The row selected by the user.</param>
  internal async Task OpenSearchHitAsync(SearchHit hit)
  {
    if (IsBusy)
      return;

    IsBusy = true;
    try
    {
      var origin = CurrentLocation();
      var document = FindSearchTab(hit.Source);
      if (document == null && Path.IsPathFullyQualified(hit.Path) && await _dialogs.GetLocalFileAsync(hit.Path) is { } file)
      {
        await OpenDocumentAsync(file);
        document = FindSourceDocument(hit.Path);
      }

      if (document == null)
        throw new IOException($"Cannot open {hit.Path}.");

      DockFactory.Activate(document);
      if (!hit.IsFile && document.Editor.Text != hit.Source.Text)
        throw new IOException("The file changed. Search again for the current location.");

      if (!hit.IsFile)
        document.Editor.NavigateTo(hit.Line, hit.Column, hit.Length);

      if (origin != null && origin != CurrentLocation())
      {
        Remember(_back, origin.Value);

        _forward.Clear();
        UpdateHistoryCommands();
      }
    }
    catch (Exception ex)
    {
      Status = FindResults.Summary = ex.Message;
    }
    finally
    {
      IsBusy = false;
    }
  }

  /// <summary>Uses actual project membership including linked paths outside the solution directory.</summary>
  /// <param name="node">The project or solution node.</param>
  /// <param name="search">Scope snapshot to populate.</param>
  private static void CollectProjectPaths(WorkspaceNode node, TextSearch search)
  {
    if (node.IsProject && node.ProjectFiles is { } files)
    {
      search.Paths.UnionWith(files.Keys);
      // Project folders load lazily. Search their disk contents even when collapsed.
      search.Folders.Add((node.DirectoryPath, node.Items));
      return;
    }

    if (!node.IsDirectory && !node.IsPlaceholder)
      search.Paths.Add(node.Path);

    foreach (var child in node.Children)
      CollectProjectPaths(child, search);
  }

  /// <summary>Finds the active file's project or the startup project.</summary>
  /// <param name="node">Solution subtree to inspect.</param>
  private WorkspaceNode? FindSearchProject(WorkspaceNode node)
  {
    if (node.IsProject)
      return node;

    if (!node.IsDirectory || node.CanExpand)
      return null;

    WorkspaceNode? fallback = null;
    foreach (var child in node.Children)
    {
      if (FindSearchProject(child) is not { } project)
        continue;

      if (Editor.LocalFilePath is { } path && (project.ProjectFiles?.ContainsKey(path) == true || project.Items?.Includes(path) == true))
        return project;

      if (project.IsStartupProject)
        fallback = project;
    }

    return fallback;
  }

  /// <summary>Resolves open files by path and untitled tabs by their original identifier.</summary>
  /// <param name="source">The snapshot used by a search.</param>
  private EditorDocument? FindSearchTab(SearchSource source)
  {
    foreach (var document in Documents)
      if ((source.TabId != null && document.Id == source.TabId) || document.Editor.LocalFilePath is { } local && PathComparer.Equals(local, source.Path))
        return document;

    return null;
  }

  /// <summary>Restores the result list at its last docking location.</summary>
  private void ShowFindResults() => DockFactory.ShowBottomTool(FindResults);
}
