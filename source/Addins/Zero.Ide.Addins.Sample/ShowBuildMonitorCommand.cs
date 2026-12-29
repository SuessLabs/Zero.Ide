// Copyright Xeno Innovations, Inc. 2026
// See the LICENSE file in the project root for more information.

using System;
using System.IO;
using Zero.Ide.Extensibility;
using Zero.Ide.Extensibility.Build;
using Zero.Ide.Extensibility.Commands;
using Zero.Ide.Extensibility.Workbench;

namespace Zero.Ide.Addins.Sample;

/// <summary>Shows a docked monitor for compiler attempts completed after the command is first opened.</summary>
public sealed class ShowBuildMonitorCommand : IIdeCommand
{
  private IDisposable? _subscription;
  private IIdeTextPanel? _panel;

  /// <summary>Shows the panel and subscribes once to compiler results.</summary>
  /// <param name="context">The host services used to display the panel and observe builds.</param>
  public void Execute(IIdeExtensionContext context)
  {
    _panel = context.ShowTextPanel("Zero.Ide.Sample.BuildMonitor", "Build Monitor");
    if (_subscription is not null)
      return;

    _panel.Text = "Build a source file to see its compiler result here.";
    _subscription = context.SubscribeToBuilds(OnBuildCompleted);
  }

  /// <summary>Stops observing compiler results when the IDE shuts down.</summary>
  public void Dispose()
  {
    _subscription?.Dispose();
    _subscription = null;
    _panel = null;
  }

  /// <summary>Displays the latest compiler outcome and output.</summary>
  /// <param name="build">The completed compiler attempt.</param>
  private void OnBuildCompleted(IdeBuildCompletedEvent build)
  {
    if (_panel is not null)
      _panel.Text = $"{Path.GetFileName(build.SourcePath)} ({build.Configuration}) — {(build.Succeeded ? "Succeeded" : "Failed")}{Environment.NewLine}{build.Output}";
  }
}
