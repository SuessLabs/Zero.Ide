// Copyright Xeno Innovations, Inc. 2026
// See the LICENSE file in the project root for more information.

using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Dock.Avalonia.Controls;
using Moq;
using Zero.Ide.Addins;
using Zero.Ide.Docking;
using Zero.Ide.Events;
using Zero.Ide.Services;
using Zero.Ide.ViewModels;

namespace Zero.Ide.Tests;

/// <summary>Verifies the packaged sample can be discovered, activated, docked, and updated by a build notification.</summary>
[TestClass]
[DoNotParallelize]
public class AddinIntegrationTests
{
  /// <summary>Verifies manifest discovery and the rendered Git panel follow the current workspace and show real Git changes.</summary>
  [TestMethod]
  public async Task GitPanelShowsCurrentWorkspaceBranchAndChangesAsync()
  {
    using var fixture = new TemporaryDirectory();
    var workspace = Directory.CreateDirectory(Path.Combine(fixture.Path, "workspace with spaces")).FullName;
    var outside = Directory.CreateDirectory(Path.Combine(fixture.Path, "ordinary folder")).FullName;
    await RunGitAsync(workspace, "init", "--initial-branch=topic");
    File.WriteAllText(Path.Combine(workspace, "tracked.zasm"), "ret");
    File.WriteAllText(Path.Combine(workspace, "old name.zasm"), "nop");
    await RunGitAsync(workspace, "add", ".");
    await RunGitAsync(workspace, "-c", "user.name=IDE Test", "-c", "user.email=ide@example.invalid",
      "-c", "commit.gpgsign=false", "-c", "core.hooksPath=" + Path.Combine(fixture.Path, "no-hooks"),
      "commit", "-m", "Fixture");
    File.AppendAllText(Path.Combine(workspace, "tracked.zasm"), "\nnop");
    File.WriteAllText(Path.Combine(workspace, "café.zasm"), "ret");
    await RunGitAsync(workspace, "mv", "old name.zasm", "new name.zasm");

    using var host = new AddinHost();
    var command = host.Discover(Path.Combine(fixture.Path, "registry"), AppContext.BaseDirectory, Path.Combine(fixture.Path, "packages"))
      .Single(item => item.Label == "Git");

    await HeadlessTest.RunAsync(async () =>
    {
      using var events = new IdeEventService();
      var dialogs = new Mock<IEditorDialogService>();
      dialogs.SetupSequence(d => d.OpenFolderAsync()).ReturnsAsync(workspace).ReturnsAsync(outside);
      using var shell = new MainWindowViewModel(new EditorViewModel(), dialogs.Object, events: events);
      var context = new AddinContext(shell.DockFactory, events, () => shell.SolutionExplorer.WorkspacePath);
      var window = new Window
      {
        Width = 1000,
        Height = 700,
        Content = new DockControl { Layout = shell.Layout, Factory = shell.DockFactory, InitializeFactory = false, InitializeLayout = false },
      };

      try
      {
        window.Show();
        command.Execute(context);
        window.UpdateLayout();
        Dispatcher.UIThread.RunJobs();
        var view = window.GetVisualDescendants().OfType<Views.AddinTextPanelView>().Single();
        var panel = (AddinTextPanel)view.DataContext!;
        Assert.Contains("Open a workspace folder", panel.Text);

        await WaitForPanelAsync(panel, "Branch: topic", shell.CmdOpenFolder.Execute);
        Assert.Contains("tracked.zasm — Unstaged: Modified", panel.Text);
        Assert.Contains("café.zasm — Untracked", panel.Text);
        Assert.Contains("old name.zasm → new name.zasm — Staged: Renamed", panel.Text);

        await RunGitAsync(workspace, "add", "tracked.zasm");
        await WaitForPanelAsync(panel, "tracked.zasm — Staged: Modified", () => command.Execute(context));

        await WaitForPanelAsync(panel, "not in a Git repository", shell.CmdOpenFolder.Execute);
        Assert.DoesNotContain("Branch: topic", panel.Text);
      }
      finally
      {
        host.Dispose();
        window.Close();
      }
    });
  }

  /// <summary>Runs a Git command in an isolated test repository.</summary>
  /// <param name="directory">The temporary repository directory.</param>
  /// <param name="arguments">The Git arguments to execute.</param>
  private static async Task RunGitAsync(string directory, params string[] arguments)
  {
    var start = new ProcessStartInfo("git") { WorkingDirectory = directory, UseShellExecute = false, RedirectStandardError = true };
    foreach (var argument in arguments)
      start.ArgumentList.Add(argument);

    using var process = Process.Start(start)!;
    var error = process.StandardError.ReadToEndAsync();
    await process.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(10));
    Assert.AreEqual(0, process.ExitCode, await error);
  }

  /// <summary>Waits for a triggered workspace operation to update the add-in panel.</summary>
  /// <param name="panel">The docked panel whose text is observed.</param>
  /// <param name="expected">The expected substring of the resulting panel text.</param>
  /// <param name="trigger">The operation that changes the workspace.</param>
  private static async Task WaitForPanelAsync(AddinTextPanel panel, string expected, Action trigger)
  {
    var changed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
    var observable = (INotifyPropertyChanged)panel;
    PropertyChangedEventHandler handler = (_, args) =>
    {
      if (args.PropertyName == nameof(panel.Text) && panel.Text.Contains(expected, StringComparison.Ordinal))
        changed.TrySetResult();
    };
    observable.PropertyChanged += handler;
    try
    {
      trigger();
      await changed.Task.WaitAsync(TimeSpan.FromSeconds(10));
    }
    finally
    {
      observable.PropertyChanged -= handler;
    }
  }

  /// <summary>Loads the sample through the real registry and checks the rendered dock panel after a Lite.EventIPC notification.</summary>
  [TestMethod]
  public async Task BuildMonitorDiscoversAndRendersCompilerResultAsync()
  {
    using var registry = new TemporaryDirectory();
    using var host = new AddinHost();
    var command = host.Discover(registry.Path, AppContext.BaseDirectory, System.IO.Path.Combine(registry.Path, "Packages"))
      .Single(item => item.Label == "Build Monitor");

    await HeadlessTest.RunAsync(async () =>
    {
      using var events = new IdeEventService();
      using var shell = new MainWindowViewModel(new EditorViewModel(), Mock.Of<IEditorDialogService>(), events: events);
      var context = new AddinContext(shell.DockFactory, events);

      var window = new Window
      {
        Width = 1000,
        Height = 700,
        Content = new DockControl { Layout = shell.Layout, Factory = shell.DockFactory, InitializeFactory = false, InitializeLayout = false },
      };

      try
      {
        window.Show();
        command.Execute(context);
        window.UpdateLayout();
        Dispatcher.UIThread.RunJobs();

        var view = window.GetVisualDescendants().OfType<Views.AddinTextPanelView>().Single();
        var panel = (AddinTextPanel)view.DataContext!;
        Assert.Contains("Build a source file", panel.Text);

        shell.DockFactory.CloseDockable(panel);
        command.Execute(context);
        window.UpdateLayout();
        Dispatcher.UIThread.RunJobs();
        Assert.AreSame(panel, window.GetVisualDescendants().OfType<Views.AddinTextPanelView>().Single().DataContext);

        var updated = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        ((INotifyPropertyChanged)panel).PropertyChanged += (_, args) =>
        {
          if (args.PropertyName == nameof(panel.Text))
            updated.TrySetResult();
        };
        events.Publish(new BuildCompletedEvent(Guid.NewGuid(), System.IO.Path.GetFullPath("sample.zasm"),
          "Debug", BuildExecutionMode.Build, false, new CompilerResult(0, "Compiler output", "sample.exe"), null));

        await updated.Task.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.Contains("Succeeded", ((SelectableTextBlock)window.GetVisualDescendants().OfType<Views.AddinTextPanelView>().Single().Content!).Text ?? string.Empty);
        Assert.Contains("Compiler output", panel.Text);
      }
      finally
      {
        host.Dispose();
        window.Close();
      }
    });
  }

  /// <summary>Owns the isolated add-in registry used by the test.</summary>
  private sealed class TemporaryDirectory : IDisposable
  {
    /// <summary>Gets the absolute path of the registry created just for this test.</summary>
    public string Path { get; } = Directory.CreateTempSubdirectory("zero-addins-test-").FullName;

    /// <summary>Deletes the fixture, including Git objects that are read-only on Windows.</summary>
    public void Dispose()
    {
      if (OperatingSystem.IsWindows())
      {
        foreach (var file in Directory.EnumerateFiles(Path, "*", SearchOption.AllDirectories))
        {
          var attributes = File.GetAttributes(file);
          if ((attributes & FileAttributes.ReadOnly) != 0)
            File.SetAttributes(file, attributes & ~FileAttributes.ReadOnly);
        }
      }

      Directory.Delete(Path, recursive: true);
    }
  }
}
