// Copyright Xeno Innovations, Inc. 2026
// See the LICENSE file in the project root for more information.

using System;
using System.ComponentModel;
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

    /// <summary>Deletes the test registry after the add-in engine has shut down.</summary>
    public void Dispose() => Directory.Delete(Path, recursive: true);
  }
}
