// Copyright Xeno Innovations, Inc. 2026
// See the LICENSE file in the project root for more information.

using System;
using System.Linq;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Dock.Avalonia.Controls;
using Dock.Model.Core;
using Moq;
using Zero.Ide.Docking;
using Zero.Ide.Services.Dialogs;
using Zero.Ide.ViewModels;
using Zero.Ide.ViewModels.Editor;
using Zero.Ide.Views.Addins;

namespace Zero.Ide.Tests;

/// <summary>Exercises native floating window closure independently of closing a dock tab.</summary>
[TestClass]
[DoNotParallelize]
public class FloatingToolTests
{
  /// <summary>Verifies that reopening an add-in panel reuses its tab beside Output and Error List.</summary>
  [TestMethod]
  public async Task BottomPanelSharesOutputDockAsync() =>
    await WithWorkbenchAsync((shell, window) =>
    {
      static Control CreateCheckBox()
      {
        return new CheckBox { Content = "Example task" };
      }

      var request = Tuple.Create("Example.Tasks", "Tasks", CreateCheckBox);
      Assert.IsTrue(shell.Commands.Execute("Zero.Ide.View.ShowBottomPanel", request));

      Dispatcher.UIThread.RunJobs();
      var dock = (IDock)shell.Output.Owner!;

      Assert.AreSame(dock, shell.ErrorList.Owner);
      Assert.AreEqual("Example.Tasks", dock.ActiveDockable!.Id);
      Assert.Contains(box => Equals(box.Content, "Example task"), window.GetVisualDescendants().OfType<CheckBox>());

      shell.CmdBuildOutput.Execute();
      Assert.IsTrue(shell.Commands.Execute("Zero.Ide.View.ShowBottomPanel", request));
      var visibleDockables = dock.VisibleDockables;
      Assert.IsNotNull(visibleDockables);
      Assert.ContainsSingle(tool => tool.Id == "Example.Tasks", visibleDockables);
    });

  /// <summary>Checks that a hidden tab cannot retain a closed host as its restore destination.</summary>
  /// <returns>A task that completes when the hidden tool has been reopened in the workbench.</returns>
  [TestMethod]
  public async Task ClosingSharedHostReleasesHiddenTabsAsync() =>
    await WithWorkbenchAsync((shell, window) =>
    {
      var factory = shell.DockFactory;
      shell.CmdBuildOutput.Execute();
      factory.FloatDockable(shell.Output);
      var root = factory.FindRoot(shell.Output, _ => true)!;
      var host = root.Window?.Host as Window;
      Assert.IsNotNull(host);

      factory.MoveDockable((IDock)shell.ErrorList.Owner!, (IDock)shell.Output.Owner!, shell.ErrorList, shell.Output);
      factory.HideDockable(shell.ErrorList);
      Assert.Contains(shell.ErrorList, root.HiddenDockables!);

      host.Close();
      Dispatcher.UIThread.RunJobs();

      Assert.IsNull(shell.ErrorList.Owner);
      Assert.IsNull(shell.ErrorList.OriginalOwner);
      Assert.DoesNotContain(shell.ErrorList, root.HiddenDockables!);

      shell.CmdErrorList.Execute();
      AssertVisible(window, shell.ErrorList);
    });

  /// <summary>Checks that a new tool needs no command-specific recovery after its native host closes.</summary>
  /// <returns>A task that completes after reattaching the tool to a live dock.</returns>
  [TestMethod]
  public async Task NativeCloseReleasesUnregisteredToolAsync() =>
    await WithWorkbenchAsync((shell, window) =>
    {
      shell.CmdBuildOutput.Execute();
      var factory = shell.DockFactory;
      var dock = (IDock)shell.Output.Owner!;
      var tool = new Dock.Model.Mvvm.Controls.Tool { Id = "NewTool", Title = "New Tool", CanFloat = true };

      factory.AddDockable(dock, tool);
      factory.FloatDockable(tool);

      Dispatcher.UIThread.RunJobs();
      var host = factory.FindRoot(tool, _ => true)?.Window?.Host as Window;
      Assert.IsNotNull(host);

      var previous = (IDock)tool.Owner!;
      var cancel = true;
      host.Closing += (_, args) => args.Cancel = cancel;
      host.Close();
      Dispatcher.UIThread.RunJobs();

      Assert.IsTrue(host.IsVisible);
      Assert.AreSame(previous, tool.Owner);
      Assert.Contains(tool, previous.VisibleDockables!);

      cancel = false;
      host.Close();
      Dispatcher.UIThread.RunJobs();

      Assert.IsNull(tool.Owner);
      Assert.IsNull(tool.OriginalOwner);
      Assert.DoesNotContain(tool, previous.VisibleDockables!);

      factory.AddDockable(dock, tool);
      factory.SetActiveDockable(tool);
      Assert.AreSame(shell.Layout, factory.FindRoot(tool, _ => true));
      Assert.AreSame(tool, dock.ActiveDockable);
    });

  /// <summary>Closes a floating tool twice and verifies its command restores visible content each time.</summary>
  /// <param name="name">The tool to float and reopen.</param>
  /// <returns>A task that completes after both close and reopen cycles.</returns>
  [TestMethod]
  [DataRow("Output")]
  [DataRow("Error List")]
  [DataRow("Find Results")]
  [DataRow("Solution Explorer")]
  [DataRow("Debugger")]
  public async Task ReopenAfterNativeCloseAsync(string name) =>
    await WithWorkbenchAsync((shell, window) =>
    {
      var factory = shell.DockFactory;
      (IDockable Tool, Action Show) scenario = name switch
      {
        "Output" => (shell.Output, () => shell.CmdBuildOutput.Execute()),
        "Error List" => (shell.ErrorList, () => shell.CmdErrorList.Execute()),
        "Find Results" => (shell.FindResults, () => shell.CmdFindResults.Execute()),
        "Solution Explorer" => (shell.SolutionExplorer, () => shell.CmdShowSolutionExplorer.Execute()),
        "Debugger" => (shell.Debugger, () => factory.SetDebuggerVisible(true)),
        _ => throw new ArgumentOutOfRangeException(nameof(name)),
      };

      scenario.Show();
      var tool = scenario.Tool;
      for (var i = 0; i < 2; i++)
      {
        AssertVisible(window, tool);
        factory.FloatDockable(tool);
        var host = factory.FindRoot(tool, _ => true)?.Window?.Host as Window;
        Assert.IsNotNull(host);
        AssertVisible(host, tool);

        host.Close();
        Dispatcher.UIThread.RunJobs();
        Assert.IsFalse(host.IsVisible);

        if (tool == shell.Debugger && i == 1)
          factory.SetDebuggerVisible(false);

        scenario.Show();
        AssertVisible(window, tool);
        Assert.AreSame(shell.Layout, factory.FindRoot(tool, _ => true));
        Assert.AreSame(tool, ((IDock)tool.Owner!).ActiveDockable);
      }
    });

  /// <summary>Verifies a shared floating host stays intact until closed and both tools can then reopen.</summary>
  /// <returns>A task that completes after restoring each tool independently.</returns>
  [TestMethod]
  public async Task SharedHostRestoresEachToolAsync() =>
    await WithWorkbenchAsync((shell, window) =>
    {
      var factory = shell.DockFactory;
      var panel = new AddinTreePanel { Id = "TestPanel", Title = "Test Panel", CanFloat = false };
      factory.ShowAddinPanel(panel);
      shell.CmdBuildOutput.Execute();
      factory.FloatDockable(shell.Output);
      var host = factory.FindRoot(shell.Output, _ => true)?.Window?.Host as Window;

      Assert.IsNotNull(host);

      factory.MoveDockable((IDock)panel.Owner!, (IDock)shell.Output.Owner!, panel, shell.Output);
      factory.ShowAddinPanel(panel);
      AssertVisible(host, panel);

      shell.CmdBuildOutput.Execute();
      AssertVisible(host, shell.Output);

      Assert.AreSame(panel.Owner, shell.Output.Owner);
      host.Close();
      Dispatcher.UIThread.RunJobs();

      factory.ShowAddinPanel(panel);
      AssertVisible(window, panel);

      shell.CmdBuildOutput.Execute();
      AssertVisible(window, shell.Output);

      Assert.AreSame(shell.ErrorList.Owner, shell.Output.Owner);
      Assert.AreNotSame(panel.Owner, shell.Output.Owner);
    });

  /// <summary>Checks the native top resize zones without capturing title-bar drags or other borders.</summary>
  [TestMethod]
  public void TopResizeLeavesOtherWindowInputAlone()
  {
    var size = new Size(520, 405);
    Assert.AreEqual(13, FloatingWindowResize.HitTest(new Point(0, 0), size, WindowState.Normal, true));
    Assert.AreEqual(12, FloatingWindowResize.HitTest(new Point(260, 5.5), size, WindowState.Normal, true));
    Assert.AreEqual(14, FloatingWindowResize.HitTest(new Point(519, 1), size, WindowState.Normal, true));

    foreach (var point in new[] { new Point(260, 6), new Point(1, 20), new Point(260, 404), new Point(-1, 1), new Point(520, 0) })
      Assert.AreEqual(0, FloatingWindowResize.HitTest(point, size, WindowState.Normal, true));

    Assert.AreEqual(0, FloatingWindowResize.HitTest(new Point(10, 1), size, WindowState.Normal, false));
    Assert.AreEqual(0, FloatingWindowResize.HitTest(new Point(10, 1), size, WindowState.Maximized, true));
    Assert.AreEqual(0, FloatingWindowResize.HitTest(new Point(10, 1), size, WindowState.FullScreen, true));
  }

  /// <summary>Checks the rendered tool view rather than relying on the dock's owner reference.</summary>
  /// <param name="window">The expected visible host.</param>
  /// <param name="tool">The model that must be displayed exactly once.</param>
  private static void AssertVisible(Window window, IDockable tool)
  {
    window.UpdateLayout();
    Dispatcher.UIThread.RunJobs();
    window.UpdateLayout();

    Assert.IsTrue(window.IsVisible);
    Assert.ContainsSingle(view => view is UserControl or AddinTextPanelView && view.IsEffectivelyVisible && view.DataContext == tool,
      window.GetVisualDescendants().OfType<Control>(), tool.Title);
  }

  /// <summary>Runs a docking scenario with a rendered workbench and cleans up all floating hosts.</summary>
  /// <param name="scenario">The operations and assertions to run on the UI thread.</param>
  /// <returns>A task that completes when all windows have been closed.</returns>
  private static Task WithWorkbenchAsync(Action<MainWindowViewModel, Window> scenario) =>
    HeadlessTest.RunAsync(() =>
    {
      using var shell = new MainWindowViewModel(new EditorViewModel(), Mock.Of<IEditorDialogService>());
      var window = new Window
      {
        Width = 1200,
        Height = 800,
        Content = new DockControl
        {
          Layout = shell.Layout,
          Factory = shell.DockFactory,
          InitializeFactory = false,
          InitializeLayout = false,
        },
      };

      try
      {
        window.Show();
        Dispatcher.UIThread.RunJobs();
        scenario(shell, window);
      }
      finally
      {
        shell.DockFactory.ApproveApplicationClose();
        shell.DockFactory.CloseFloatingWindows();
        window.Close();
        Dispatcher.UIThread.RunJobs();
      }
    });
}
