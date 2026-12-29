// Copyright Xeno Innovations, Inc. 2026
// See the LICENSE file in the project root for more information.

using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Zero.Ide.Extensibility;
using Zero.Ide.Extensibility.Commands;
using Zero.Ide.Extensibility.Workbench;

namespace Zero.Ide.Addins.Git;

/// <summary>Shows Git status in a docked panel and refreshes when the workspace changes.</summary>
public sealed class ShowGitCommand : IIdeCommand
{
  private readonly CancellationTokenSource _lifetime = new();

  private IIdeTreePanel? _panel;
  private string? _inputWorkspacePath;
  private bool _mutatingRepository;
  private CancellationTokenSource? _refresh;
  private IDisposable? _workspaceSubscription;
  private IDisposable? _repositorySubscription;
  private GitChanges? _lastStatus;
  private bool _refreshPending;

  /// <summary>Stops receiving workspace changes and cancels any in-progress status request.</summary>
  public void Dispose()
  {
    StopWatching();
    _lifetime.Cancel();
    _lifetime.Dispose();
  }

  private void StopWatching()
  {
    if (_panel is not null)
      _panel.Hidden -= StopWatching;

    _panel = null;
    _refreshPending = false;
    _repositorySubscription?.Dispose();
    _repositorySubscription = null;
    _workspaceSubscription?.Dispose();
    _workspaceSubscription = null;

    var refresh = _refresh;
    _refresh = null;

    refresh?.Cancel();
  }

  /// <summary>Shows the Git panel and refreshes it for the open workspace.</summary>
  /// <param name="context">The IDE services for finding the workspace and displaying the panel.</param>
  public void Execute(IIdeExtensionContext context)
  {
    var panel = context.ShowTreePanel("Zero.Ide.Git.Status", "Git");
    panel.Input ??= new IdeTreePanelInput("Commit message", "Commit", message => _ = CommitAsync(panel, context, message));

    if (_panel is null)
    {
      _panel = panel;
      panel.Hidden += StopWatching;
      _workspaceSubscription = context.SubscribeToWorkspaceChanges(() => _ = RefreshAsync(panel, context));
    }

    _ = RefreshAsync(panel, context);
  }

  /// <summary>Updates whether the Git panel can submit a commit message.</summary>
  /// <param name="panel">The Git tree panel.</param>
  /// <param name="available">Whether there are staged changes and Git can accept a commit.</param>
  private static void SetCommitAvailability(IIdeTreePanel panel, bool available)
  {
    if (panel.Input is { } input && input.CanSubmit != available)
      panel.Input = input with { CanSubmit = available };
  }

  /// <summary>Commits the index of the open repository with the submitted message.</summary>
  /// <param name="panel">The Git panel holding the draft and staged status.</param>
  /// <param name="context">The IDE context used to find the open workspace.</param>
  /// <param name="message">The user-entered commit message.</param>
  private Task CommitAsync(IIdeTreePanel panel, IIdeExtensionContext context, string message)
  {
    if (context.WorkspacePath is not { } workspacePath ||
        panel.Input?.CanSubmit != true ||
        string.IsNullOrWhiteSpace(message))
      return Task.CompletedTask;

    return RunMutationAsync(panel, context, workspacePath, ["commit", "--message", message],
      "commit staged files", "Committing staged files…", message);
  }

  /// <summary>Loads and opens the diff for one staged or unstaged file.</summary>
  /// <param name="context">The IDE services that display the diff document.</param>
  /// <param name="workspacePath">The workspace the selected file came from.</param>
  /// <param name="change">The selected file and comparison type.</param>
  private async Task OpenDiffAsync(IIdeExtensionContext context, string workspacePath, GitChange change)
  {
    if (!string.Equals(context.WorkspacePath, workspacePath, StringComparison.Ordinal))
      return;

    var lifetime = _lifetime.Token;
    using var request = CancellationTokenSource.CreateLinkedTokenSource(lifetime);

    request.CancelAfter(TimeSpan.FromSeconds(15));

    var kind = change.Staged ? "Staged" : "Unstaged";
    var id = $"GitDiff:{workspacePath.Length}:{workspacePath}:{kind}:{change.Path}";
    var title = $"{Path.GetFileName(change.Path)} ({kind})";

    IdeDiff diff;

    try
    {
      diff = await GitDiff.ReadAsync(workspacePath, change, request.Token);
    }
    catch (Exception ex)
    {
      var message = request.IsCancellationRequested
        ? "Git diff timed out."
        : ex.Message;

      diff = new IdeDiff(kind, "Git", [new IdeDiffRow(string.Empty, message)]);
    }

    if (!lifetime.IsCancellationRequested && string.Equals(context.WorkspacePath, workspacePath, StringComparison.Ordinal))
      context.ShowDiff(id, title, diff);
  }

  /// <summary>Updates the panel after Git returns and discards results from superseded requests.</summary>
  /// <param name="panel">The docked panel to update on the IDE thread.</param>
  /// <param name="context">The IDE context used for workspace changes and opening diff tabs.</param>
  /// <param name="notice">The optional operation result to display alongside the refreshed status.</param>
  /// <param name="automatic">Preserve the current tree and draft while reading a filesystem update.</param>
  private async Task RefreshAsync(IIdeTreePanel panel, IIdeExtensionContext context, string? notice = null, bool automatic = false)
  {
    if (_panel is null)
      return;

    if (automatic && (_mutatingRepository || _refresh is not null))
    {
      _refreshPending = true;
      return;
    }

    _refreshPending = false;
    var previous = _refresh;
    _refresh = null;

    previous?.Cancel();
    if (!automatic)
    {
      panel.Items = [];
      _lastStatus = null;
      SetCommitAvailability(panel, false);
    }

    var workspacePath = context.WorkspacePath;

    if (_inputWorkspacePath != workspacePath)
    {
      _repositorySubscription?.Dispose();
      _repositorySubscription = null;
      _inputWorkspacePath = workspacePath;
      panel.InputText = string.Empty;
    }

    if (workspacePath is null)
    {
      panel.Text = "Open a workspace folder to see its Git status.";
      return;
    }

    _repositorySubscription ??= GitRepositoryWatch.Subscribe(workspacePath, GitChangeKind.All,
      () => _ = RefreshAsync(panel, context, automatic: true));

    using var refresh = new CancellationTokenSource(TimeSpan.FromSeconds(15));
    _refresh = refresh;
    if (!automatic)
      panel.Text = "Reading Git status…";

    try
    {
      var status = await GitStatus.ReadAsync(workspacePath, refresh.Token);
      if (!ReferenceEquals(_refresh, refresh) || (automatic && _mutatingRepository))
        return;

      if (automatic && _lastStatus is { } last && SameStatus(last, status))
        return;

      _lastStatus = status;
      panel.Text = notice is null ? status.Heading : $"{status.Heading}\n{notice}";
      List<IdeTreeItem> staged = [], unstaged = [];
      foreach (var change in status.Files)
      {
        var section = change.Staged ? staged : unstaged;
        section.Add(new IdeTreeItem(GitStatus.Label(change), Open: () => _ = OpenDiffAsync(context, workspacePath, change))
        {
          ContextAction = new IdeTreeItemAction(
            change.Staged ? "Unstage" : "Stage",
            () => _ = UpdateIndexAsync(panel, context, workspacePath, change)),
        });
      }

      if (status.Heading.StartsWith("Branch: ", StringComparison.Ordinal))
        panel.Items = [new IdeTreeItem($"Staged ({staged.Count})", staged), new IdeTreeItem($"Unstaged ({unstaged.Count})", unstaged)];

      SetCommitAvailability(panel, staged.Count > 0 && !_mutatingRepository);
    }
    catch (OperationCanceledException) when (refresh.IsCancellationRequested)
    {
      if (ReferenceEquals(_refresh, refresh))
        panel.Text = "Git status timed out. Choose Tools > Git to try again.";
    }
    catch (Exception ex)
    {
      if (ReferenceEquals(_refresh, refresh))
        panel.Text = $"Unable to read Git status: {ex.Message}";
    }
    finally
    {
      if (ReferenceEquals(_refresh, refresh))
      {
        _refresh = null;
        if (_refreshPending && !_mutatingRepository)
          _ = RefreshAsync(panel, context, automatic: true);
      }
    }
  }

  private static bool SameStatus(GitChanges previous, GitChanges current)
  {
    if (previous.Heading != current.Heading || previous.Files.Count != current.Files.Count)
      return false;

    for (var i = 0; i < current.Files.Count; i++)
      if (previous.Files[i] != current.Files[i])
        return false;

    return true;
  }

  /// <summary>Runs one repository change at a time and refreshes the Git tree when it completes.</summary>
  /// <param name="panel">The Git panel receiving progress and the refreshed status.</param>
  /// <param name="context">The IDE context used to check whether the workspace changed.</param>
  /// <param name="workspacePath">The workspace where the action was requested.</param>
  /// <param name="arguments">The Git command and arguments to execute.</param>
  /// <param name="action">The operation description used in error messages.</param>
  /// <param name="progress">The text shown while Git is running.</param>
  /// <param name="commitMessage">The submitted draft to clear after a successful commit.</param>
  private async Task RunMutationAsync(IIdeTreePanel panel, IIdeExtensionContext context, string workspacePath,
    IReadOnlyList<string> arguments, string action, string progress, string? commitMessage = null)
  {
    if (_mutatingRepository || _lifetime.IsCancellationRequested || context.WorkspacePath != workspacePath)
      return;

    _mutatingRepository = true;
    SetCommitAvailability(panel, false);

    using var request = CancellationTokenSource.CreateLinkedTokenSource(_lifetime.Token);

    request.CancelAfter(TimeSpan.FromSeconds(commitMessage is null ? 15 : 120));
    panel.Text = progress;
    string? notice = null;

    try
    {
      var root = await GitStatus.FindRootAsync(workspacePath, request.Token);
      var result = await GitStatus.RunAsync(root, arguments, request.Token);
      if (result.ExitCode != 0)
      {
        notice = $"Unable to {action}. {result.Error}";
      }
      else if (commitMessage is not null)
      {
        if (context.WorkspacePath == workspacePath && panel.InputText == commitMessage)
          panel.InputText = string.Empty;

        notice = "Committed staged files.";
      }
    }
    catch (OperationCanceledException) when (request.IsCancellationRequested)
    {
      notice = $"Git timed out while trying to {action}.";
    }
    catch (Exception ex)
    {
      notice = $"Unable to {action}. {ex.Message}";
    }
    finally
    {
      _mutatingRepository = false;
    }

    if (!_lifetime.IsCancellationRequested)
      await RefreshAsync(panel, context, context.WorkspacePath == workspacePath ? notice : null);
  }

  /// <summary>Stages or unstages the selected file and refreshes the current workspace's tree.</summary>
  /// <param name="panel">The Git tree to refresh after the operation.</param>
  /// <param name="context">The IDE context used to identify the current workspace.</param>
  /// <param name="workspacePath">The workspace the selected file came from.</param>
  /// <param name="change">The file and index operation selected by the user.</param>
  private Task UpdateIndexAsync(IIdeTreePanel panel, IIdeExtensionContext context, string workspacePath, GitChange change)
  {
    // Path-only reset also handles repositories that have no first commit yet.
    List<string> arguments = change.Staged
      ? ["reset", "-q", "--"]
      : ["add", "-A", "--"];

    arguments.Add(change.Path);

    if (change.Code == 'R' && change.OriginalPath is { } original)
      arguments.Add(original);

    return RunMutationAsync(panel, context, workspacePath, arguments,
      change.Staged ? "unstage file" : "stage file", change.Staged ? "Unstaging file…" : "Staging file…");
  }
}
