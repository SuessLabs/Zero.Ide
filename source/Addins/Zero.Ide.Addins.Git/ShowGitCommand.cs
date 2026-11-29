// Copyright Xeno Innovations, Inc. 2026
// See the LICENSE file in the project root for more information.

using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Zero.Ide.Extensibility;

namespace Zero.Ide.Addins.Git;

/// <summary>Shows Git status in a docked panel and refreshes when the workspace changes.</summary>
public sealed class ShowGitCommand : IIdeCommand
{
  private readonly CancellationTokenSource _lifetime = new();
  private IDisposable? _workspaceSubscription;
  private CancellationTokenSource? _refresh;

  /// <summary>Shows the Git panel and refreshes it for the open workspace.</summary>
  /// <param name="context">The IDE services for finding the workspace and displaying the panel.</param>
  public void Execute(IIdeExtensionContext context)
  {
    var panel = context.ShowTreePanel("Zero.Ide.Git.Status", "Git");
    _workspaceSubscription ??= context.SubscribeToWorkspaceChanges(() => _ = RefreshAsync(panel, context));
    _ = RefreshAsync(panel, context);
  }

  /// <summary>Stops receiving workspace changes and cancels any in-progress status request.</summary>
  public void Dispose()
  {
    _workspaceSubscription?.Dispose();
    _workspaceSubscription = null;
    var refresh = _refresh;
    _refresh = null;
    refresh?.Cancel();
    _lifetime.Cancel();
    _lifetime.Dispose();
  }

  /// <summary>Updates the panel after Git returns and discards results from superseded requests.</summary>
  /// <param name="panel">The docked panel to update on the IDE thread.</param>
  /// <param name="context">The IDE context used for workspace changes and opening diff tabs.</param>
  private async Task RefreshAsync(IIdeTreePanel panel, IIdeExtensionContext context)
  {
    var previous = _refresh;
    _refresh = null;
    previous?.Cancel();
    panel.Items = [];
    var workspacePath = context.WorkspacePath;
    if (workspacePath is null)
    {
      panel.Text = "Open a workspace folder to see its Git status.";
      return;
    }

    using var refresh = new CancellationTokenSource(TimeSpan.FromSeconds(15));
    _refresh = refresh;
    panel.Text = "Reading Git status…";
    try
    {
      var status = await GitStatus.ReadAsync(workspacePath, refresh.Token);
      if (!ReferenceEquals(_refresh, refresh))
        return;

      panel.Text = status.Heading;
      List<IdeTreeItem> staged = [], unstaged = [];
      foreach (var change in status.Files)
      {
        var section = change.Staged ? staged : unstaged;
        section.Add(new IdeTreeItem(GitStatus.Label(change), Open: () => _ = OpenDiffAsync(context, workspacePath, change)));
      }

      if (status.Heading.StartsWith("Branch: ", StringComparison.Ordinal))
        panel.Items = [new IdeTreeItem($"Staged ({staged.Count})", staged), new IdeTreeItem($"Unstaged ({unstaged.Count})", unstaged)];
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
        _refresh = null;
    }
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
      var message = request.IsCancellationRequested ? "Git diff timed out." : ex.Message;
      diff = new IdeDiff(kind, "Git", [new IdeDiffRow(string.Empty, message)]);
    }

    if (!lifetime.IsCancellationRequested && string.Equals(context.WorkspacePath, workspacePath, StringComparison.Ordinal))
      context.ShowDiff(id, title, diff);
  }
}
