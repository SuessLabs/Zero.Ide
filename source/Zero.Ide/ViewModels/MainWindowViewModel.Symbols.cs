// Copyright Xeno Innovations, Inc. 2026
// See the LICENSE file in the project root for more information.

using System;
using System.Threading;
using System.Threading.Tasks;
using Prism.Commands;
using Zero.Ide.Models;
using Zero.Ide.Services.Editor;
using static Zero.Ide.Services.Workspace.ProjectWorkspaceLoader;

namespace Zero.Ide.ViewModels;

/// <summary>Resolves the symbol under the caret within the active project and coordinates definition jumps, reference searches and rename previews.</summary>
public partial class MainWindowViewModel
{
  private SymbolIndex _symbols = new();

  /// <summary>Specifies how the editor uses the lookup results for the symbol under the caret.</summary>
  private enum SymbolAction
  {
    /// <summary>Opens the unique declaration or lists candidate definitions in Find Results.</summary>
    Definition,

    /// <summary>Lists the symbol's declarations and uses in Find Results.</summary>
    References,

    /// <summary>Validates a proposed name and previews the affected occurrences for confirmation before applying edits.</summary>
    Rename,
  }

  /// <summary>Gets the command that lists declarations and uses in Find Results.</summary>
  public DelegateCommand CmdFindAllReferences { get; }

  /// <summary>Gets the command that navigates to the declaration under the caret.</summary>
  public DelegateCommand CmdGoToDefinition { get; }

  /// <summary>Gets the command that previews a project-wide identifier change.</summary>
  public DelegateCommand CmdRenameSymbol { get; }

  /// <summary>Indexes immutable buffers, navigates a unique definition or presents a reviewed list of matches.</summary>
  /// <param name="action">Operation selected in the Edit menu or by keyboard.</param>
  private async Task LookupSymbolAsync(SymbolAction action)
  {
    if (IsBusy || ActiveDocument is not { } document || (action == SymbolAction.Rename && IsDebugging))
      return;

    IsBusy = true;
    SearchHit? target = null;

    try
    {
      var editor = document.Editor;
      var key = editor.LocalFilePath ?? document.Id!;
      var caret = editor.Document.GetOffset(editor.CaretLine, editor.CaretColumn);
      var root = SymbolRoot(editor.LocalFilePath);
      var scope = CaptureSearch(SearchScope.CurrentDocument);

      if (root?.IsProject == true)
        CollectProjectPaths(root, scope);
      else if (root != null)
        scope.Folders.Add((root.Path, null));

      var bindings = Workspaces.Bindings;
      Status = "Indexing symbols…";
      var lookup = await Task.Run(() => _symbols.Lookup(scope, bindings, key, caret, CancellationToken.None));

      if (ActiveDocument != document || editor.Text != scope.Open[key].Text)
        throw new InvalidOperationException("The active editor changed. Try the command again.");

      string? replacement = null;
      if (action == SymbolAction.Rename)
      {
        lookup.ValidateRename(null);
        if (root?.IsProject == true)
        {
          var project = Workspaces.ReadProject(root.Path);
          var comparer = bindings.Symbols(scope.Open[key].Path)!.NameComparer;
          if (comparer.Equals(project.Options.EntryPoint, lookup.Name))
            throw new InvalidOperationException("This name is configured as the project entry point. Update the project settings before renaming.");
        }

        replacement = await _dialogs.RenameSymbolAsync(lookup.Name);
        if (replacement == null || replacement == lookup.Name)
        {
          Status = "Rename canceled.";
          return;
        }

        lookup.ValidateRename(replacement);
      }

      var definitions = action == SymbolAction.Definition;
      var hits = await Task.Run(() => lookup.Hits(definitions, replacement));
      var label = definitions ? "definition(s)" : replacement == null ? "occurrence(s)" : "proposed edit(s)";

      Status = $"{lookup.Name} — {hits.Count} {label}" + (lookup.Skipped == 0 ? "" : $" ({lookup.Skipped} files skipped)");

      if (definitions && hits.Count == 1)
      {
        target = hits[0];
      }
      else
      {
        FindResults.Show(hits, Status, replacement != null);
        ShowFindResults();
      }
    }
    catch (Exception ex)
    {
      Status = ex.Message;
      FindResults.Show([], Status, false);
      ShowFindResults();
    }
    finally
    {
      IsBusy = false;
    }

    if (target != null)
      await OpenSearchHitAsync(target);
  }

  /// <summary>Creates an editor command that prevents concurrent indexing and edits during debugging.</summary>
  /// <param name="action">Requested navigation or rename operation.</param>
  private DelegateCommand SymbolCommand(SymbolAction action) =>
    new DelegateCommand(async () => await LookupSymbolAsync(action),
      () => HasActiveDocument && !IsBusy && (action != SymbolAction.Rename || !IsDebugging))
      .ObservesProperty(() => HasActiveDocument)
      .ObservesProperty(() => IsBusy)
      .ObservesProperty(() => IsDebugging);

  /// <summary>Chooses the active file's owning project independently of the selected explorer row.</summary>
  /// <param name="path">Absolute editor path or null for an untitled document.</param>
  private WorkspaceNode? SymbolRoot(string? path)
  {
    if (path == null || SolutionExplorer.Roots.Count == 0)
      return null;

    var root = SolutionExplorer.Roots[0];
    if (!root.IsSolution && !root.IsProject)
      return IsWithinDirectory(root.Path, path) ? root : null;

    return Owner(root);

    WorkspaceNode? Owner(WorkspaceNode node)
    {
      if (node.IsProject)
        return node.ProjectFiles?.ContainsKey(path) == true || node.Items?.Includes(path) == true ? node : null;

      foreach (var child in node.Children)
        if (Owner(child) is { } found)
          return found;

      return null;
    }
  }
}
