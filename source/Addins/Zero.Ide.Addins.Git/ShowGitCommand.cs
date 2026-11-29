// Copyright Xeno Innovations, Inc. 2026
// See the LICENSE file in the project root for more information.

using System;
using System.Threading;
using System.Threading.Tasks;
using Zero.Ide.Extensibility;

namespace Zero.Ide.Addins.Git;

/// <summary>Shows Git status in a docked panel and refreshes when the workspace changes.</summary>
public sealed class ShowGitCommand : IIdeCommand
{
  private IDisposable? _workspaceSubscription;
  private CancellationTokenSource? _refresh;

  /// <summary>Shows the Git panel and refreshes it for the open workspace.</summary>
  /// <param name="context">The IDE services for finding the workspace and displaying the panel.</param>
  public void Execute(IIdeExtensionContext context)
  {
    var panel = context.ShowTextPanel("Zero.Ide.Git.Status", "Git");
    _workspaceSubscription ??= context.SubscribeToWorkspaceChanges(() => _ = RefreshAsync(panel, context.WorkspacePath));
    _ = RefreshAsync(panel, context.WorkspacePath);
  }

  /// <summary>Stops receiving workspace changes and cancels any in-progress status request.</summary>
  public void Dispose()
  {
    _workspaceSubscription?.Dispose();
    _workspaceSubscription = null;
    var refresh = _refresh;
    _refresh = null;
    refresh?.Cancel();
  }

  /// <summary>Updates the panel after Git returns and discards results from superseded requests.</summary>
  /// <param name="panel">The docked panel to update on the IDE thread.</param>
  /// <param name="workspacePath">The current workspace path, if one is open.</param>
  private async Task RefreshAsync(IIdeTextPanel panel, string? workspacePath)
  {
    var previous = _refresh;
    _refresh = null;
    previous?.Cancel();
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
      if (ReferenceEquals(_refresh, refresh))
        panel.Text = status;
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
}
