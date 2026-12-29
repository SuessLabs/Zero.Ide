// Copyright Xeno Innovations, Inc. 2026
// See the LICENSE file in the project root for more information.

using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using Prism.Commands;
using Zero.Ide.Docking;
using Zero.Ide.Extensibility.Formatting;
using Zero.Ide.Models;
using Zero.Ide.Services;

namespace Zero.Ide.ViewModels;

/// <summary>Coordinates project settings tabs, XML editors and document formatting.</summary>
public partial class MainWindowViewModel
{
  private readonly List<ProjectPropertiesDocument> _properties = [];

  /// <summary>Gets whether the active tab supports saving.</summary>
  public bool CanSaveActive => HasActiveDocument || ActiveProperties != null;

  /// <summary>Gets the command that formats the active text using its language provider.</summary>
  public DelegateCommand CmdFormatDocument { get; }

  /// <summary>Gets the selected project properties tab, if any.</summary>
  internal ProjectPropertiesDocument? ActiveProperties => _activeReadOnlyDocument as ProjectPropertiesDocument;

  /// <summary>Searches the workspace subtree for a project by manifest path.</summary>
  /// <param name="node">The workspace node to inspect.</param>
  /// <param name="path">The project manifest path to match.</param>
  /// <returns>The matching project node, or null if no project matches.</returns>
  private static WorkspaceNode? FindProjectNode(WorkspaceNode node, string path)
  {
    if (node.IsProject)
      return SameSource(node.Path, path) ? node : null;

    foreach (var child in node.Children)
      if (FindProjectNode(child, path) is { } match)
        return match;

    return null;
  }

  /// <summary>Resolves pending edits in the specified properties tabs.</summary>
  /// <param name="tabs">The properties tabs to check for unsaved edits.</param>
  /// <returns>A task returning true if every properties tab can close.</returns>
  private async Task<bool> ConfirmPropertiesAsync(IReadOnlyList<ProjectPropertiesDocument> tabs)
  {
    foreach (var tab in tabs)
    {
      if (!tab.IsModified)
        continue;

      DockFactory.ShowProperties(tab);
      var result = await _dialogs.ConfirmSaveAsync(tab.Title!);
      if (result == SaveChangesChoice.Cancel ||
         (result == SaveChangesChoice.Save && !await SavePropertiesAsync(tab)))
        return false;
    }

    return true;
  }

  /// <summary>Formats the active buffer using the project formatting preferences.</summary>
  /// <returns>A task that completes when the formatting request finishes.</returns>
  private Task FormatDocumentAsync()
  {
    var formatter = Workspaces.Addins.GetCodeFormatter(Path.GetExtension(Editor.FileName))
      ?? throw new InvalidOperationException("No formatter is registered for this file type.");

    var settings = Editor.Settings;

    var options = Editor.ProjectFormatting
      ?? new CodeFormattingOptions(
        ColumnWidth: 100,
        TabWidth: settings.IndentationSize,
        IndentWidth: settings.IndentationSize,
        LineEndings: CodeFormattingOptions.DefaultLineEndingsPreserve,
        Spaces: settings.ConvertTabsToSpaces,
        Trim: settings.TrimTrailingWhitespaceOnSave);

    var formatted = formatter.Format(Editor.Text, options);
    if (formatted != Editor.Text)
      Editor.Document.Replace(0, Editor.Document.TextLength, formatted);

    return Task.CompletedTask;
  }

  /// <summary>Looks up formatting preferences for the project containing the file.</summary>
  /// <param name="path">The path to inspect.</param>
  /// <returns>The project formatting options, or null if unavailable.</returns>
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

  /// <summary>Opens or activates the selected project's properties tab.</summary>
  /// <returns>A task that completes when the properties request is handled.</returns>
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

  /// <summary>Reports a competing draft without replacing either tab's changes.</summary>
  /// <param name="path">The project being saved.</param>
  /// <param name="otherTab">The name of the tab containing unsaved changes.</param>
  /// <returns>False to stop the current save operation.</returns>
  private bool ProjectSaveConflict(string path, string otherTab)
  {
    Status = $"Cannot save {Path.GetFileName(path)}. {otherTab} has unsaved changes. Keep a copy or discard one draft before saving.";
    return false;
  }

  /// <summary>Refreshes the explorer, compiler settings and configuration selector after a save.</summary>
  /// <param name="path">The saved project's local path.</param>
  private void RefreshSavedProject(string path)
  {
    var manifest = SolutionExplorer.SolutionPath ?? path;
    var workspace = Workspaces.Load(manifest);
    SolutionExplorer.LoadManifest(manifest, workspace.Root);
    SetStartupProject(workspace.StartupProject, manifestOpen: true);
    SolutionExplorer.SelectedNode = FindProjectNode(workspace.Root, path) ?? workspace.Root;
  }

  /// <summary>Routes Save to the active project properties tab or text editor.</summary>
  /// <returns>A task that completes when the active save request finishes.</returns>
  private async Task SaveActiveAsync()
  {
    if (ActiveProperties is { } tab)
      await SavePropertiesAsync(tab);
    else if (ActiveDocument is { } document)
      await SaveAsync(document, false);
  }

  /// <summary>Saves pending project edits before resolving build inputs.</summary>
  /// <param name="path">The project manifest to check.</param>
  /// <returns>True if the project is ready to use.</returns>
  private async Task<bool> SavePendingProjectAsync(string path)
  {
    if (FindSourceDocument(path) is { Editor.IsModified: true } xml)
      return await SaveAsync(xml, false);

    var tab = _properties.Find(page => SameSource(page.ProjectPath, path));
    return tab is null || !tab.IsModified || await SavePropertiesAsync(tab);
  }

  /// <summary>Saves the property pages and updates a clean XML tab and its file hash.</summary>
  /// <param name="tab">The properties document being saved.</param>
  /// <returns>True if the project was saved successfully.</returns>
  private async Task<bool> SavePropertiesAsync(ProjectPropertiesDocument tab)
  {
    var xml = FindSourceDocument(tab.ProjectPath);
    if (xml?.Editor.IsModified == true)
      return ProjectSaveConflict(tab.ProjectPath, "The XML editor");

    if (tab.Save() is not { } project)
    {
      DockFactory.ShowProperties(tab);
      Status = tab.Error;
      return false;
    }

    RefreshSavedProject(project.Path);
    if (xml?.File is { } file)
    {
      var snapshot = await EditorFile.ReadAsync(file);
      // The user may have typed while the file was being read.
      if (!xml.Editor.IsModified)
      {
        xml.FileEncoding = snapshot.Encoding;
        xml.SavedContentsHash = snapshot.ContentsHash;
        if (xml.Editor.Text != snapshot.Text)
          xml.Editor.Load(snapshot.Text, file.Name);
      }
    }

    Status = $"Saved {Path.GetFileName(project.Path)}";
    return true;
  }
}
