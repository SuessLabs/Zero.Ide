// Copyright Xeno Innovations, Inc. 2026
// See the LICENSE file in the project root for more information.

using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using Avalonia.Platform.Storage;
using Prism.Commands;
using Zero.Ide.Docking;
using Zero.Ide.Extensibility;
using Zero.Ide.Models;
using Zero.Ide.Services;

namespace Zero.Ide.ViewModels;

public partial class MainWindowViewModel
{
  private readonly List<ProjectPropertiesDocument> _properties = [];
  internal ProjectPropertiesDocument? ActiveProperties => _activeReadOnlyDocument as ProjectPropertiesDocument;
  public bool CanSaveActive => HasActiveDocument || ActiveProperties != null;
  public DelegateCommand CmdFormatDocument { get; }

  private Task OpenPropertiesAsync()
  {
    if (SolutionExplorer.SelectedNode is { IsProject: true } node)
    {
      var tab = _properties.Find(page => SameSource(page.ProjectPath, node.Path));
      if (tab is null)
      {
        tab = new ProjectPropertiesDocument(Workspaces, node.Path, BuildConfiguration);
        _properties.Add(tab);
      }

      DockFactory.ShowProperties(tab);
    }

    return Task.CompletedTask;
  }

  private async Task SaveActiveAsync()
  {
    if (ActiveProperties is { } tab)
      SaveProperties(tab);
    else if (ActiveDocument is { } document)
      await SaveAsync(document, false);
  }

  private bool SavePendingProperties(string path)
  {
    var tab = _properties.Find(page => SameSource(page.ProjectPath, path));
    return tab is null || !tab.IsModified || SaveProperties(tab);
  }

  private bool SaveProperties(ProjectPropertiesDocument tab)
  {
    if (tab.Save() is not { } project)
    {
      DockFactory.ShowProperties(tab);
      Status = tab.Error;
      return false;
    }

    var manifest = SolutionExplorer.SolutionPath ?? project.Path;
    var workspace = Workspaces.Load(manifest);
    SolutionExplorer.LoadManifest(manifest, workspace.Root);
    SetStartupProject(workspace.StartupProject, manifestOpen: true);
    SolutionExplorer.SelectedNode = FindProjectNode(workspace.Root, project.Path) ?? workspace.Root;
    Status = $"Saved {Path.GetFileName(project.Path)}";
    return true;
  }

  private static WorkspaceNode? FindProjectNode(WorkspaceNode node, string path)
  {
    if (node.IsProject)
      return SameSource(node.Path, path) ? node : null;

    foreach (var child in node.Children)
      if (FindProjectNode(child, path) is { } match)
        return match;

    return null;
  }

  private async Task<bool> ConfirmPropertiesAsync(IReadOnlyList<ProjectPropertiesDocument> tabs)
  {
    foreach (var tab in tabs)
    {
      if (!tab.IsModified)
        continue;

      DockFactory.ShowProperties(tab);
      var result = await _dialogs.ConfirmSaveAsync(tab.Title!);
      if (result == SaveChangesChoice.Cancel || (result == SaveChangesChoice.Save && !SaveProperties(tab)))
        return false;
    }

    return true;
  }

  private CodeFormattingOptions? FormattingFor(string? path)
  {
    if (path == null || SolutionExplorer.Roots.Count == 0 || !SolutionExplorer.CanCloseManifest)
      return null;

    return FindStyle(SolutionExplorer.Roots[0]);

    CodeFormattingOptions? FindStyle(WorkspaceNode node)
    {
      if (node.IsProject)
        return node.ProjectFiles?.ContainsKey(path) == true ? node.Formatting : null;

      foreach (var child in node.Children)
        if (FindStyle(child) is { } style)
          return style;

      return null;
    }
  }

  private Task FormatDocumentAsync()
  {
    var formatter = Workspaces.Addins.GetCodeFormatter(Path.GetExtension(Editor.FileName))
      ?? throw new InvalidOperationException("No formatter is registered for this file type.");
    var settings = Editor.Settings;
    var options = Editor.ProjectFormatting ?? new CodeFormattingOptions(100, settings.IndentationSize, settings.IndentationSize,
      "Preserve", settings.ConvertTabsToSpaces, settings.TrimTrailingWhitespaceOnSave);
    var formatted = formatter.Format(Editor.Text, options);
    if (formatted != Editor.Text)
      Editor.Document.Replace(0, Editor.Document.TextLength, formatted);

    return Task.CompletedTask;
  }
}
