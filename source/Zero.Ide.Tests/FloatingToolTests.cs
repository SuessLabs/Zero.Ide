// Copyright Xeno Innovations, Inc. 2026
// See the LICENSE file in the project root for more information.

using System;
using System.Linq;
using System.Threading.Tasks;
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
        Content = new DockControl { Layout = shell.Layout, Factory = shell.DockFactory, InitializeFactory = false, InitializeLayout = false },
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
