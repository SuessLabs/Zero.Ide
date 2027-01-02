// Copyright Xeno Innovations, Inc. 2026
// See the LICENSE file in the project root for more information.

using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Dock.Avalonia.Controls;
using Dock.Model.Controls;
using Dock.Model.Core;
using Moq;
using Prism.Mvvm;
using Zero.Ide.Services.Dialogs;
using Zero.Ide.Services.Editor;
using Zero.Ide.Tests.Helpers;
using Zero.Ide.ViewModels;
using Zero.Ide.ViewModels.Editor;
using Zero.Ide.Views;
using Zero.Ide.Views.Editor;

namespace Zero.Ide.Tests;

[TestClass]
[DoNotParallelize]
public class SearchTests
{
  /// <summary>Verifies the main editor and the detached search host share the keyboard commands.</summary>
  [TestMethod]
  public async Task KeyboardRoutingAsync() =>
    await HeadlessTest.RunAsync(() =>
  {
    using var shell = new MainWindowViewModel(new EditorViewModel(), Mock.Of<IEditorDialogService>());
    ViewModelLocationProvider.SetDefaultViewModelFactory(type => type == typeof(MainWindowViewModel) ? shell : Activator.CreateInstance(type)!);
    MainWindow? window = null;

    try
    {
      window = new MainWindow();
      window.Show();
      Dispatcher.UIThread.RunJobs();
      window.UpdateLayout();

      var editor = window.GetVisualDescendants().OfType<EditorView>().Single(v => v.IsEffectivelyVisible).Editor;
      editor.TextArea.Focus();

      window.KeyPressQwerty(PhysicalKey.F, RawInputModifiers.Control);
      Dispatcher.UIThread.RunJobs();
      Assert.IsNotNull(shell.Search.Owner);

      var host = (Window)shell.DockFactory.FindRoot(shell.Search, _ => true)!.Window!.Host!;
      host.KeyPressQwerty(PhysicalKey.H, RawInputModifiers.Control | RawInputModifiers.Shift);
      Dispatcher.UIThread.RunJobs();

      Assert.IsTrue(shell.Search.IsReplace);
      Assert.IsTrue(shell.Search.InFiles);

      shell.CmdFindResults.Execute();
      shell.DockFactory.MoveDockable((IDock)shell.Search.Owner!, (IDock)shell.FindResults.Owner!, shell.Search, shell.FindResults);
      Dispatcher.UIThread.RunJobs();

      shell.Search.CmdFind.Execute();
      Dispatcher.UIThread.RunJobs();

      Assert.AreSame(shell.FindResults.Owner, shell.Search.Owner);
      Assert.Contains(view => view.IsEffectivelyVisible, window.GetVisualDescendants().OfType<SearchView>());

      shell.Search.CmdClose.Execute();
      Dispatcher.UIThread.RunJobs();
    }
    finally
    {
      shell.DockFactory.ApproveApplicationClose();
      window?.Close();
      Dispatcher.UIThread.RunJobs();
      shell.DockFactory.CloseFloatingWindows();
      ViewModelLocationProvider.SetDefaultViewModelFactory(type => Activator.CreateInstance(type)!);
    }
  });

  /// <summary>Verifies project scope respects membership before nested folders have been expanded.</summary>
  [TestMethod]
  public async Task ProjectScopeAsync() =>
    await HeadlessTest.RunAsync(async () =>
  {
    using var temp = new TemporaryDirectory();
    Directory.CreateDirectory(Path.Combine(temp.Path, "nested"));

    var project = Path.Combine(temp.Path, "Sample.zproj");
    File.WriteAllText(project, """<Project><Entry Path="main.zasm"/><ItemGroup><None Remove="excluded.zh"/></ItemGroup></Project>""");

    foreach (var name in new[] { "main.zasm", "nested/items.zh", "excluded.zh" })
      File.WriteAllText(Path.Combine(temp.Path, name), "needle");

    using var shell = new MainWindowViewModel(new EditorViewModel(), Mock.Of<IEditorDialogService>());
    await shell.OpenWorkspaceFileAsync(project);

    var search = shell.Search;
    search.ScopeIndex = (int)SearchScope.CurrentProject;
    search.Text = "needle";
    await search.CmdSearchAll.Execute();
    await WaitAsync(() => !search.Running);

    Assert.HasCount(2, shell.FindResults.Rows, search.Message);
    Assert.Contains(row => row.FileName == "items.zh", shell.FindResults.Rows);

    await search.CmdSearchAll.Execute();
    search.CmdStop.Execute();
    Assert.IsFalse(search.Running);
  });

  /// <summary>Checks that both find shortcuts reopen a visible floating search tool after repeated closes.</summary>
  /// <param name="nativeClose">Whether to close the host window instead of using the tool command.</param>
  /// <returns>A task that completes after both shortcuts have reopened the tool.</returns>
  [TestMethod]
  [DataRow(true)]
  [DataRow(false)]
  public async Task ReopenFloatingSearchAsync(bool nativeClose) =>
    await HeadlessTest.RunAsync(() =>
  {
    using var shell = new MainWindowViewModel(new EditorViewModel(), Mock.Of<IEditorDialogService>());
    ViewModelLocationProvider.SetDefaultViewModelFactory(type => type == typeof(MainWindowViewModel) ? shell : Activator.CreateInstance(type)!);
    MainWindow? window = null;

    try
    {
      window = new MainWindow();
      window.Show();
      Dispatcher.UIThread.RunJobs();
      window.UpdateLayout();

      var editor = window.GetVisualDescendants().OfType<EditorView>().Single(v => v.IsEffectivelyVisible).Editor;
      shell.Search.Text = "retained";

      foreach (var files in new[] { false, true, false })
      {
        window.Activate();
        editor.TextArea.Focus();
        window.KeyPressQwerty(PhysicalKey.F, files ? RawInputModifiers.Control | RawInputModifiers.Shift : RawInputModifiers.Control);
        Dispatcher.UIThread.RunJobs();
        Assert.AreEqual(files, shell.Search.InFiles);
        var host = shell.DockFactory.FindRoot(shell.Search, _ => true)?.Window?.Host as Window;

        Assert.IsNotNull(host);
        Assert.IsTrue(host.IsVisible);
        host.UpdateLayout();
        Assert.Contains(view => view.IsEffectivelyVisible, host.GetVisualDescendants().OfType<SearchView>());
        Assert.AreEqual("retained", shell.Search.Text);

        if (nativeClose)
          host.Close();
        else
          shell.Search.CmdClose.Execute();

        Dispatcher.UIThread.RunJobs();
      }
    }
    finally
    {
      shell.DockFactory.ApproveApplicationClose();
      window?.Close();
      Dispatcher.UIThread.RunJobs();
      shell.DockFactory.CloseFloatingWindows();
      ViewModelLocationProvider.SetDefaultViewModelFactory(type => Activator.CreateInstance(type)!);
    }
  });

  /// <summary>Exercises one floating host, field changes, wraparound and result navigation.</summary>
  [TestMethod]
  public async Task SharedFloatingSearchAsync() =>
    await HeadlessTest.RunAsync(async () =>
  {
    using var shell = new MainWindowViewModel(new EditorViewModel(), Mock.Of<IEditorDialogService>());
    shell.Editor.Text = "one two\nONE more";

    var window = new Window
    {
      Width = 1100,
      Height = 760,
      Content = new DockControl { Layout = shell.Layout, Factory = shell.DockFactory, InitializeFactory = false, InitializeLayout = false },
    };

    try
    {
      window.Show();
      Dispatcher.UIThread.RunJobs();

      var search = shell.Search;
      search.CmdFind.Execute();
      Dispatcher.UIThread.RunJobs();

      var host = (Window)shell.DockFactory.FindRoot(search, _ => true)!.Window!.Host!;
      host.UpdateLayout();
      Assert.IsTrue(host.IsVisible);

      var tool = host.GetVisualDescendants().OfType<SearchView>().Single(v => v.IsEffectivelyVisible);
      var query = tool.FindControl<TextBox>("QueryBox")!;
      query.Text = "one";
      Assert.AreEqual("one", search.Text);

      search.CmdFindNext.Execute();
      Dispatcher.UIThread.RunJobs();
      var editor = window.GetVisualDescendants().OfType<EditorView>().Single(v => v.IsEffectivelyVisible).Editor;
      Assert.AreEqual("one", editor.SelectedText);

      search.CmdFindPrevious.Execute();
      Dispatcher.UIThread.RunJobs();
      Assert.AreEqual("ONE", editor.SelectedText);

      search.CmdReplace.Execute();
      search.Replacement = "three";
      search.CmdReplaceOne.Execute();
      Dispatcher.UIThread.RunJobs();
      Assert.AreEqual("one two\nthree more", shell.Editor.Text);

      search.CmdFindInFiles.Execute();
      Assert.AreSame(host, (Window)shell.DockFactory.FindRoot(search, _ => true)!.Window!.Host!);
      Assert.IsTrue(search.InFiles);

      await search.CmdSearchAll.Execute();
      await WaitAsync(() => !search.Running);

      Assert.HasCount(1, shell.FindResults.Rows, search.Message);
      Assert.AreEqual(Alignment.Bottom, ((IToolDock)shell.FindResults.Owner!).Alignment);
      Assert.AreSame(shell.ErrorList.Owner, shell.FindResults.Owner);

      shell.FindResults.Selected = shell.FindResults.Rows[0];
      shell.FindResults.CmdOpen.Execute();
      Dispatcher.UIThread.RunJobs();
      Assert.AreEqual("one", editor.SelectedText);

      search.CmdGoToLine.Execute();
      search.Location = "2";
      search.CmdSubmit.Execute();
      Dispatcher.UIThread.RunJobs();
      Assert.AreEqual(2, editor.TextArea.Caret.Line);

      search.CmdGoToFile.Execute();
      await WaitAsync(() => !search.Running);
      Assert.HasCount(1, search.Files);
      Assert.IsNotNull(shell.DockFactory.FindRoot(search, _ => true)?.Window?.Host);
    }
    finally
    {
      shell.DockFactory.ApproveApplicationClose();
      window.Close();
      shell.DockFactory.CloseFloatingWindows();
    }
  });

  /// <summary>Checks regex replacement previews against dirty tabs and unopened UTF-8 BOM files.</summary>
  [TestMethod]
  public async Task WorkspacePreviewAndApplyAsync() =>
    await HeadlessTest.RunAsync(async () =>
  {
    using var temp = new TemporaryDirectory();
    var folder = Directory.CreateDirectory(Path.Combine(temp.Path, "nested"));
    var closed = Path.Combine(folder.FullName, "other.zh");
    var open = Path.Combine(temp.Path, "open.zasm");

    File.WriteAllText(closed, "skip\r\nfoo12 Foo22 foo23x", new UTF8Encoding(true));
    File.WriteAllText(open, "disk");
    File.WriteAllText(Path.Combine(temp.Path, "excluded.txt"), "foo99");

    var dialogs = new Mock<IEditorDialogService>();
    dialogs.Setup(d => d.GetLocalFileAsync(open)).ReturnsAsync(LocalTestFile.Create(open).Object);

    using var shell = new MainWindowViewModel(new EditorViewModel(), dialogs.Object);
    shell.SolutionExplorer.LoadFolder(temp.Path);
    await shell.OpenWorkspaceFileAsync(open);

    shell.Editor.Text = "foo78 foo11";

    var search = shell.Search;
    search.ScopeIndex = (int)SearchScope.Workspace;
    search.IsReplace = true;
    search.Mask = "*.zh;*.zasm";
    search.Text = @"foo(\d+)";
    search.UseRegex = search.WholeWords = search.CaseSensitive = true;
    search.Replacement = "bar$1";
    await search.CmdSearchAll.Execute();

    await WaitAsync(() => !search.Running);

    var results = shell.FindResults;
    Assert.HasCount(3, results.Rows, search.Message);
    Assert.AreEqual(2, results.Rows.Single(h => h.Path == closed).Line);
    Assert.IsTrue(results.CanApply);
    Assert.AreEqual("foo78 foo11", shell.Editor.Text);
    Assert.Contains("foo12", File.ReadAllText(closed));

    results.CmdApply.Execute();
    await WaitAsync(() => !shell.IsBusy);
    Assert.AreEqual("bar78 bar11", shell.Editor.Text, results.Summary);
    Assert.AreEqual("disk", File.ReadAllText(open));
    Assert.AreEqual("skip\r\nbar12 Foo22 foo23x", File.ReadAllText(closed));
    Assert.IsTrue(File.ReadAllBytes(closed).AsSpan().StartsWith(Encoding.UTF8.Preamble));

    shell.Editor.Document.UndoStack.Undo();
    Assert.AreEqual("foo78 foo11", shell.Editor.Text);

    search.Text = "bar12";
    await search.CmdSearchAll.Execute();
    await WaitAsync(() => !search.Running);

    File.WriteAllText(closed, "externally changed");
    results.CmdApply.Execute();
    await WaitAsync(() => !shell.IsBusy);

    Assert.AreEqual("externally changed", File.ReadAllText(closed));
    Assert.IsFalse(results.CanApply);

    search.Text = "(";
    await search.CmdSearchAll.Execute();
    await WaitAsync(() => !search.Running);
    Assert.IsFalse(string.IsNullOrEmpty(search.Message));
  });

  /// <summary>Waits for a dispatcher operation without blocking the test UI.</summary>
  /// <param name="done">Condition set by the command on completion.</param>
  private static async Task WaitAsync(Func<bool> done)
  {
    for (var i = 0; i < 250 && !done(); i++)
      await Task.Delay(10);

    Assert.IsTrue(done());
  }
}
