// Copyright 2026-2027 Xeno Innovations, Inc.
// See the LICENSE file in the project root for more information.
// File: MainWindowViewModel.Session.cs

using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using Avalonia.Threading;
using Zero.Ide.Docking;
using Zero.Ide.Models;
using Zero.Ide.Services.Workspace;
using Zero.Ide.ViewModels.Editor;
using static Zero.Ide.Services.Workspace.ProjectWorkspaceLoader;

namespace Zero.Ide.ViewModels;

/// <summary>Saves workspace checkpoints, restores tabs, layout and build configuration, and recovers unsaved buffers after an interrupted session.</summary>
public partial class MainWindowViewModel
{
  private readonly WorkspaceStateStore? _sessions;
  private bool _checkingSession;
  private DispatcherTimer? _checkpointTimer;

  /// <summary>Captures immutable UI snapshots before queuing their serialization.</summary>
  internal Task CheckpointAsync() => SaveCheckpointAsync(CaptureWorkspace(), CaptureRecovery());

  /// <summary>Offers abandoned edits before processing a file association or checking for updates.</summary>
  internal async Task StartSessionAsync()
  {
    if (_sessions == null || _checkpointTimer != null || _disposed)
      return;

    IsBusy = true;
    try
    {
      foreach (var (file, state, lease) in _sessions.Abandoned())
      {
        using (lease)
        {
          var names = new List<string>();
          foreach (var tab in state.Tabs)
            names.Add(tab.Path ?? tab.Name);

          var recover = await _dialogs.ConfirmRecoveryAsync(string.Join(Environment.NewLine, names));
          if (recover == null)
            continue;

          if (recover.Value)
          {
            if (SolutionExplorer.Roots.Count == 0 && state.Workspace is { } workspace)
            {
              try
              {
                if (Directory.Exists(workspace))
                  await OpenWorkspaceFolderAsync(workspace);
                else if (File.Exists(workspace))
                  await OpenManifestAsync(workspace);
              }
              catch (Exception ex)
              {
                Status = $"Recovering documents without their workspace: {ex.Message}";
              }
            }

            DockFactory.CloseWelcomePage();
            RemoveStartupPlaceholder();
            foreach (var tab in state.Tabs)
              await RecoverTabAsync(tab);

            // Retain the original until its replacement is durable.
            await _sessions.SaveAsync(CaptureWorkspace(), CaptureRecovery());
          }

          File.Delete(file);
        }
      }
    }
    catch (Exception ex)
    {
      Status = $"Unable to load recovery data: {ex.Message}";
    }
    finally
    {
      IsBusy = false;
    }

    _checkpointTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(3) };
    _checkpointTimer.Tick += OnCheckpointAsync;
    _checkpointTimer.Start();
  }

  /// <summary>Records logical solution groups as well as physical directories.</summary>
  /// <param name="node">Current tree item.</param>
  /// <param name="parent">Parent identity within this solution.</param>
  /// <param name="expanded">Destination for open branches.</param>
  private static void CollectExpanded(WorkspaceNode node, string parent, List<string> expanded)
  {
    if (!node.IsDirectory || !node.IsExpanded)
      return;

    var key = parent + "/" + node.Name;
    expanded.Add(key);
    foreach (var child in node.Children)
      CollectExpanded(child, key, expanded);
  }

  /// <summary>Reads only expanded directories, including nested paths initially loaded on demand.</summary>
  /// <param name="node">Current branch.</param>
  /// <param name="parent">Parent identity within the solution.</param>
  /// <param name="expanded">Previously expanded branches.</param>
  private static async Task ExpandAsync(WorkspaceNode node, string parent, HashSet<string> expanded)
  {
    if (!node.IsDirectory)
      return;

    var key = parent + "/" + node.Name;
    node.IsExpanded = expanded.Contains(key);
    if (!node.IsExpanded)
      return;

    await node.LoadChildrenAsync();
    foreach (var child in new List<WorkspaceNode>(node.Children))
      await ExpandAsync(child, key, expanded);
  }

  /// <summary>Snapshots modified buffers only, including documents without a file name.</summary>
  private RecoveryState CaptureRecovery()
  {
    var tabs = new List<RecoveryTab>();
    if (_sessions != null)
      foreach (var document in Documents)
        if (document.Editor.IsModified)
          tabs.Add(new RecoveryTab(document.Editor.LocalFilePath, document.Editor.FileName,
            document.Editor.Text, document.SavedContentsHash, document.Editor.Position));

    return new RecoveryState(SolutionExplorer.Roots.Count > 0 ? SolutionExplorer.Roots[0].Path : null, tabs);
  }

  /// <summary>Captures open tabs in dock order and the solution-specific layout.</summary>
  private WorkspaceState? CaptureWorkspace()
  {
    if (_sessions == null || SolutionExplorer.Roots is not [var root])
      return null;

    var tabs = new List<WorkspaceTab>();
    foreach (var document in DockFactory.OrderedEditors())
      if (document.Editor.LocalFilePath is { } path && ContainsWorkspaceFile(root, path))
        tabs.Add(new WorkspaceTab(path, document.Editor.Position, document.Editor.BookmarkLines()));

    var expanded = new List<string>();
    CollectExpanded(root, "", expanded);
    return new WorkspaceState(root.Path, BuildConfiguration, tabs, ActiveDocument?.Editor.LocalFilePath, expanded, DockFactory.CaptureLayout(), root.IsSolution || root.IsProject);
  }

  /// <summary>Stores the approved session and retires the recovery journal after a clean shutdown.</summary>
  /// <param name="workspace">Session before the save prompts changed the active tab.</param>
  private Task EndSessionAsync(WorkspaceState? workspace)
  {
    _checkpointTimer?.Stop();
    return SaveCheckpointAsync(workspace, new RecoveryState(null, []));
  }

  /// <summary>Checkpoints unsaved work and checks file metadata between operations.</summary>
  /// <param name="sender">Dispatcher timer.</param>
  /// <param name="args">Timer notification.</param>
  private async void OnCheckpointAsync(object? sender, EventArgs args)
  {
    if (_disposed || IsBusy || _checkingSession)
      return;

    _checkingSession = true;
    try
    {
      await CheckpointAsync();
      await CheckExternalChangesAsync();
    }
    finally
    {
      _checkingSession = false;
    }
  }

  /// <summary>Reattaches a draft only to the unchanged original, otherwise opens a separate unsaved copy.</summary>
  /// <param name="tab">Draft captured by the previous process.</param>
  private async Task RecoverTabAsync(RecoveryTab tab)
  {
    EditorDocument? document = null;
    if (tab.Path is { } path && File.Exists(path))
    {
      try
      {
        document = FindSourceDocument(path);
        if (document == null && await _dialogs.GetLocalFileAsync(path) is { } file)
        {
          await OpenDocumentAsync(file);
          document = FindSourceDocument(path);
        }
      }
      catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
      {
        Status = $"Recovered a separate copy of {tab.Name}: {ex.Message}";
      }
    }

    if (document != null && document.Editor.Text == tab.Text)
      return;

    if (document == null || document.Editor.IsModified || tab.Baseline == null || !tab.Baseline.AsSpan().SequenceEqual(document.SavedContentsHash))
    {
      var editor = new EditorViewModel(_settings);
      editor.Load("", tab.Path == null ? tab.Name : "Recovered " + tab.Name);
      document = new EditorDocument(editor);
      AddDocument(document);
      editor.RequireSave();
    }

    document.Editor.Text = tab.Text;
    document.Editor.RestorePosition(tab.Position);
    DockFactory.Activate(document);
  }

  /// <summary>Restores valid settings and available files without replacing existing unsaved tabs.</summary>
  /// <param name="root">Newly loaded workspace.</param>
  private async Task RestoreWorkspaceAsync(WorkspaceNode root)
  {
    if (_sessions == null)
      return;

    try
    {
      var state = await _sessions.LoadAsync(root.Path, root.IsSolution || root.IsProject);
      if (state == null)
        return;

      foreach (var configuration in BuildConfigurations)
        if (configuration == state.Configuration)
          BuildConfiguration = configuration;

      await ExpandAsync(root, "", new HashSet<string>(state.Expanded, PathComparer));
      EditorDocument? active = null;
      foreach (var tab in state.Tabs)
      {
        if (tab?.Path == null || !Path.IsPathFullyQualified(tab.Path) || !File.Exists(tab.Path) || !ContainsWorkspaceFile(root, tab.Path))
          continue;

        try
        {
          var document = FindSourceDocument(tab.Path);
          if (document == null && await _dialogs.GetLocalFileAsync(tab.Path) is { } file)
          {
            RemoveStartupPlaceholder();
            await OpenDocumentAsync(file);

            document = FindSourceDocument(tab.Path);
            document?.Editor.RestorePosition(tab.Position);
            document?.Editor.RestoreBookmarks(tab.Bookmarks);
          }

          if (PathComparer.Equals(tab.Path, state.Active))
            active = document;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
          Status = $"Skipped {tab.Path}: {ex.Message}";
        }
      }

      if (state.Layout != null)
        DockFactory.RestoreLayout(state.Layout);

      if (active != null)
        DockFactory.Activate(active);
    }
    catch (Exception ex)
    {
      Status = $"Workspace opened without some saved preferences: {ex.Message}";
    }
  }

  /// <summary>Saves a checkpoint while leaving an earlier good snapshot intact on failure.</summary>
  /// <param name="workspace">Session captured before tabs were closed.</param>
  /// <param name="recovery">Remaining dirty documents.</param>
  private async Task SaveCheckpointAsync(WorkspaceState? workspace, RecoveryState recovery)
  {
    if (_sessions == null)
      return;

    try
    {
      await _sessions.SaveAsync(workspace, recovery);
    }
    catch (Exception ex)
    {
      Status = $"Could not save workspace recovery data: {ex.Message}";
    }
  }
}
