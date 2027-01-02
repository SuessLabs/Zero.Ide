// Copyright Xeno Innovations, Inc. 2026
// See the LICENSE file in the project root for more information.

using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Dock.Avalonia.Controls;
using Moq;
using Prism.Dialogs;
using Zero.Ide.Addins;
using Zero.Ide.Addins.Git;
using Zero.Ide.Controls;
using Zero.Ide.Core.Services;
using Zero.Ide.Docking;
using Zero.Ide.Extensibility.Editor;
using Zero.Ide.Extensibility.Workbench;
using Zero.Ide.Models;
using Zero.Ide.Services.Dialogs;
using Zero.Ide.Services.Events;
using Zero.Ide.Tests.Helpers;
using Zero.Ide.ViewModels;
using Zero.Ide.ViewModels.Editor;
using Zero.Ide.ViewModels.Options;
using Zero.Ide.Views.Addins;
using Zero.Ide.Views.Editor;

namespace Zero.Ide.Tests.AddinIntegration;

/// <summary>Verifies discovery and docked interactions for the packaged add-ins.</summary>
[TestClass]
[DoNotParallelize]
public class GitAddinTests
{
  public TestContext TestContext { get; set; }

  /// <summary>Verifies manifest discovery and the rendered Git panel follow the current workspace and show real Git changes.</summary>
  [TestMethod]
  public async Task GitPanelShowsCurrentWorkspaceBranchAndChangesAsync()
  {
    using var fixture = new TemporaryDirectory();
    var workspace = Directory.CreateDirectory(Path.Combine(fixture.Path, "workspace with spaces")).FullName;
    var outside = Directory.CreateDirectory(Path.Combine(fixture.Path, "ordinary folder")).FullName;

    await InitializeRepositoryAsync(workspace);

    File.WriteAllText(Path.Combine(workspace, "tracked.zasm"), "ret");
    File.WriteAllText(Path.Combine(workspace, "old name.zasm"), "nop");

    await RunGitAsync(workspace, "add", ".");
    await RunGitAsync(workspace, "commit", "-m", "Fixture");

    File.AppendAllText(Path.Combine(workspace, "tracked.zasm"), "\nnop");

    await RunGitAsync(workspace, "add", "tracked.zasm");

    File.AppendAllText(Path.Combine(workspace, "tracked.zasm"), "\nint3");
    File.WriteAllText(Path.Combine(workspace, "café.zasm"), "ret");

    await RunGitAsync(workspace, "mv", "old name.zasm", "new name.zasm");

    using var host = new AddinHost();
    var command = host.Discover(Path.Combine(fixture.Path, "registry"), AppContext.BaseDirectory, Path.Combine(fixture.Path, "packages"))
      .Single(item => item.Label == "Git");

    var baseline = host.GetEditorChangeBaselineProvider();

    Assert.IsNotNull(baseline);

    var baselines = await Task.WhenAll(
      baseline.ReadBaselineAsync(Path.Combine(workspace, "tracked.zasm"), default),
      baseline.ReadBaselineAsync(Path.Combine(workspace, "café.zasm"), default),
      baseline.ReadBaselineAsync(Path.Combine(workspace, "new name.zasm"), default),
      baseline.ReadBaselineAsync(Path.Combine(outside, "local.zasm"), default));

    Assert.AreSequenceEqual(["ret", string.Empty, "nop", null], baselines);

    await HeadlessTest.RunAsync(async () =>
    {
      using var events = new IdeEventService();
      var dialogs = new Mock<IEditorDialogService>();
      dialogs.SetupSequence(d => d.OpenFolderAsync()).ReturnsAsync(workspace).ReturnsAsync(outside);

      using var shell = new MainWindowViewModel(new EditorViewModel(), dialogs.Object, events: events);
      var context = new AddinContext(shell, events);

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

        var view = window.GetVisualDescendants().OfType<AddinTreePanelView>().Single();
        var panel = (AddinTreePanel)view.DataContext!;
        Assert.IsNotNull(panel);
        Assert.Contains("Open a workspace folder", panel.Text);

        await WaitForPanelAsync(panel, "Branch: topic", shell.CmdOpenFolder.Execute);

        Assert.IsNotNull(panel.Items);
        Assert.IsNotNull(panel.Items[0]);
        Assert.AreEqual("Staged (2)", panel.Items[0].Label);
        Assert.AreEqual("Unstaged (2)", panel.Items[1].Label);

        var stagedItems = panel.Items[0].Children;
        var unstagedItems = panel.Items[1].Children;
        Assert.IsNotNull(stagedItems);
        Assert.IsNotNull(unstagedItems);
        Assert.Contains(item => item.Label == "old name.zasm → new name.zasm — Renamed", stagedItems);
        Assert.Contains(item => item.Label == "café.zasm — Untracked", unstagedItems);

        var staged = await OpenDiffAsync(window, "Staged (2)", "tracked.zasm — Modified", "HEAD");
        Assert.AreEqual("Index", staged.Diff.RightTitle);
        Assert.Contains(row => row.Added && row.Right.EndsWith("nop", StringComparison.Ordinal), staged.Diff.Rows);
        Assert.DoesNotContain(row => row.Right.Contains("int3", StringComparison.Ordinal), staged.Diff.Rows);
        Assert.IsFalse(shell.HasActiveDocument);

        var unstaged = await OpenDiffAsync(window, "Unstaged (2)", "tracked.zasm — Modified", "Index");
        Assert.AreEqual("Working tree", unstaged.Diff.RightTitle);
        Assert.Contains(row => row.Added && row.Right.EndsWith("int3", StringComparison.Ordinal), unstaged.Diff.Rows);
        Assert.AreNotSame(staged, unstaged);

        var untracked = await OpenDiffAsync(window, "Unstaged (2)", "café.zasm — Untracked", "New file");
        Assert.Contains(row => row.Added && row.Right.EndsWith("ret", StringComparison.Ordinal), untracked.Diff.Rows);

        var documentDock = (Dock.Model.Core.IDock?)untracked.Owner;
        Assert.IsNotNull(documentDock);
        Assert.IsTrue(shell.CmdCloseDocument.CanExecute());

        shell.CmdCloseDocument.Execute();
        Assert.IsNotNull(documentDock.VisibleDockables);
        Assert.DoesNotContain(untracked, documentDock.VisibleDockables);

        await UseGitMenuAsync(window, panel, "Unstaged (2)", "café.zasm — Untracked", "Stage", "Staged (3)");
        stagedItems = panel.Items[0].Children;
        Assert.IsNotNull(stagedItems);
        Assert.Contains(item => item.Label == "café.zasm — Added", stagedItems);

        await UseGitMenuAsync(window, panel, "Staged (3)", "café.zasm — Added", "Unstage", "Staged (2)");
        unstagedItems = panel.Items[1].Children;
        Assert.IsNotNull(unstagedItems);
        Assert.Contains(item => item.Label == "café.zasm — Untracked", unstagedItems);

        await UseGitMenuAsync(window, panel, "Staged (2)", "old name.zasm → new name.zasm — Renamed", "Unstage", "Staged (1)");
        unstagedItems = panel.Items[1].Children;
        Assert.IsNotNull(unstagedItems);
        Assert.Contains(item => item.Label == "old name.zasm — Deleted", unstagedItems);
        Assert.Contains(item => item.Label == "new name.zasm — Untracked", unstagedItems);
        Assert.AreEqual("nop", File.ReadAllText(Path.Combine(workspace, "new name.zasm")));

        var message = view.FindControl<TextBox>("PanelInput")!;
        var commit = view.FindControl<Button>("PanelSubmit")!;
        Assert.AreEqual("Commit", commit.Content);
        Assert.IsFalse(commit.IsEffectivelyEnabled);

        const string commitMessage = "Update the staged file\n\nKeep working tree edits.";
        message.Text = commitMessage;
        window.UpdateLayout();
        Dispatcher.UIThread.RunJobs();
        Assert.IsTrue(commit.IsEffectivelyEnabled);

        var indexLock = Path.Combine(workspace, ".git", "index.lock");
        File.WriteAllText(indexLock, string.Empty);

        try
        {
          await WaitForPanelAsync(panel, "Unable to commit staged files", ClickCommit);
          Assert.AreEqual(commitMessage, message.Text);
          Assert.AreEqual("Staged (1)", panel.Items[0].Label);
        }
        finally
        {
          File.Delete(indexLock);
        }

        await WaitForPanelAsync(panel, "Committed staged files.", ClickCommit);
        Assert.AreEqual(string.Empty, message.Text);
        Assert.AreEqual("Staged (0)", panel.Items[0].Label);
        unstagedItems = panel.Items[1].Children;
        Assert.IsNotNull(unstagedItems);
        Assert.Contains(item => item.Label == "tracked.zasm — Modified", unstagedItems);

        message.Text = "Another commit";
        Assert.IsFalse(commit.IsEffectivelyEnabled);
        Assert.AreEqual(commitMessage, (await RunGitAsync(workspace, "log", "-1", "--format=%B")).TrimEnd().Replace("\r\n", "\n"));
        Assert.AreEqual("ret\nnop", await RunGitAsync(workspace, "show", "HEAD:tracked.zasm"));

        var external = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        ((INotifyPropertyChanged)panel).PropertyChanged += (_, e) =>
        {
          if (e.PropertyName == nameof(panel.Items) && panel.Items.LastOrDefault()?.Children?.Any(
                item => item.Label.StartsWith("external.zasm", StringComparison.Ordinal)) == true)
            external.TrySetResult();
        };

        File.WriteAllText(Path.Combine(workspace, "external.zasm"), "ret");
        await external.Task.WaitAsync(TimeSpan.FromSeconds(5));

        Assert.AreEqual("Another commit", message.Text);

        var hidden = false;
        panel.Hidden += () => hidden = true;
        shell.DockFactory.HideDockable(panel);

        Assert.IsTrue(hidden);

        await WaitForPanelAsync(panel, "Branch: topic", () => command.Execute(context));
        await WaitForPanelAsync(panel, "not in a Git repository", shell.CmdOpenFolder.Execute);

        Assert.DoesNotContain("Branch: topic", panel.Text);
        Assert.IsEmpty(panel.Items);

        void ClickCommit()
        {
          window.UpdateLayout();
          var position = commit.TranslatePoint(new Point(commit.Bounds.Width / 2, commit.Bounds.Height / 2), window)!.Value;
          window.MouseDown(position, MouseButton.Left);
          window.MouseUp(position, MouseButton.Left);
        }
      }
      finally
      {
        host.Dispose();
        window.Close();
      }
    });
  }

  [TestMethod]
  public async Task InlineGitStageAndUnstageOnlyUpdateTheSelectedBlockAsync()
  {
    using var fixture = new TemporaryDirectory();
    var root = fixture.Path;
    await InitializeRepositoryAsync(root);

    const string name = "file with spaces.zasm";
    var path = Path.Combine(root, name);
    const string baseline = "a\nkeep one\nb\nkeep two\nc\n";
    const string saved = "A\nnew A\nkeep one\nB\nkeep two\n";

    File.WriteAllText(path, baseline);
    await RunGitAsync(root, "add", "--", name);
    await RunGitAsync(root, "commit", "-m", "Baseline");
    File.WriteAllText(path, saved);

    using var host = new AddinHost();
    host.Discover(Path.Combine(root, "registry"), AppContext.BaseDirectory, Path.Combine(root, "packages"));
    Assert.IsInstanceOfType<IEditorChangeStageProvider>(host.GetEditorChangeBaselineProvider());
    var provider = (IEditorChangeStageProvider)host.GetEditorChangeBaselineProvider()!;

    EditorChangeRange deletion = new(4, 5, 5, 5);
    EditorChangeRange addition = new(0, 1, 0, 2);

    var initial = await Task.WhenAll(
      provider.GetStageActionsAsync(path, baseline, saved, addition, default),
      provider.GetStageActionsAsync(path, baseline, saved, deletion, default));

    var first = initial[0];
    var last = initial[1];
    Assert.IsNotNull(first?.Stage);
    Assert.IsNotNull(last?.Stage);

    await last.Stage(default);
    Assert.AreEqual("a\nkeep one\nb\nkeep two\n", await RunGitAsync(root, "show", ":" + name));
    await Assert.ThrowsExactlyAsync<InvalidOperationException>(() => first.Stage(default));

    first = await provider.GetStageActionsAsync(path, baseline, saved, addition, default);
    Assert.IsNotNull(first?.Stage);

    await first.Stage(default);
    Assert.AreEqual("A\nnew A\nkeep one\nb\nkeep two\n", await RunGitAsync(root, "show", ":" + name));
    last = await provider.GetStageActionsAsync(path, baseline, saved, deletion, default);

    Assert.IsNotNull(last?.Unstage);
    Assert.IsNull(last.Stage);

    await last.Unstage(default);
    Assert.AreEqual("A\nnew A\nkeep one\nb\nkeep two\nc\n", await RunGitAsync(root, "show", ":" + name));
    Assert.AreEqual(saved, File.ReadAllText(path));

    var newPath = Path.Combine(root, "new file.zasm");
    File.WriteAllText(newPath, "ret");
    await HeadlessTest.RunAsync(async () =>
    {
      using var model = new EditorViewModel { LocalFilePath = newPath };
      model.Load("ret", "new file.zasm");
      var editor = new EditorView(host) { DataContext = model };
      var window = new Window { Content = editor, Width = 600, Height = 350 };

      try
      {
        window.Show();
        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();

        var margin = editor.Editor.TextArea.LeftMargins.OfType<ChangeMargin>().Single();
        var line = editor.Editor.TextArea.TextView.VisualLines[0];
        var point = margin.TranslatePoint(new Point(4, line.VisualTop + line.Height / 2), window)!.Value;

        await WaitUntilAsync(() =>
        {
          window.MouseDown(point, MouseButton.Left);
          window.MouseUp(point, MouseButton.Left);
          return FlyoutBase.GetAttachedFlyout(margin) is Flyout;
        });

        var flyout = (Flyout)FlyoutBase.GetAttachedFlyout(margin)!;
        var actions = ((StackPanel)flyout.Content!).Children.OfType<WrapPanel>().Single();
        var stage = actions.Children.OfType<Button>().Single(button => Equals(button.Content, "Stage Change"));
        var unstage = actions.Children.OfType<Button>().Single(button => Equals(button.Content, "Unstage Change"));

        await WaitUntilAsync(() => stage.IsEnabled);
        stage.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        await WaitUntilAsync(() => unstage.IsEnabled);
        Assert.AreEqual("ret", await RunGitAsync(root, "show", ":new file.zasm"));

        unstage.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        await WaitUntilAsync(() => stage.IsEnabled);

        Assert.AreEqual("", await RunGitAsync(root, "ls-files", "--", "new file.zasm"));
        Assert.AreEqual("ret", File.ReadAllText(newPath));
        Assert.AreEqual("ret", model.Text);
      }
      finally
      {
        window.Close();
      }
    });

    static async Task WaitUntilAsync(Func<bool> condition)
    {
      var wait = Stopwatch.StartNew();
      while (!condition())
      {
        Assert.IsLessThan(TimeSpan.FromSeconds(12), wait.Elapsed, "The Git action did not become available.");
        await Task.Delay(20);
      }
    }
  }

  [TestMethod]
  public async Task LinkedWorktreeFollowsSharedBranchRefsAsync()
  {
    using var fixture = new TemporaryDirectory();
    var root = Directory.CreateDirectory(Path.Combine(fixture.Path, "main")).FullName;
    var linked = Path.Combine(fixture.Path, "linked");
    await InitializeRepositoryAsync(root);

    File.WriteAllText(Path.Combine(root, "tracked.zasm"), "ret");

    await RunGitAsync(root, "add", ".");
    await RunGitAsync(root, "commit", "-m", "Initial");
    await RunGitAsync(root, "worktree", "add", "-b", "linked", linked);

    File.WriteAllText(Path.Combine(root, "tracked.zasm"), "nop");
    await RunGitAsync(root, "commit", "-am", "New revision");

    await HeadlessTest.RunAsync(async () =>
    {
      var provider = new global::Zero.Ide.Addins.Git.GitEditorChangeBaseline();
      var file = Path.Combine(linked, "tracked.zasm");
      var changed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
      using var watch = provider.WatchBaseline(file, () => changed.TrySetResult());
      Assert.IsNotNull(watch);

      await RunGitAsync(root, "update-ref", "refs/heads/linked", "HEAD");
      await changed.Task.WaitAsync(TimeSpan.FromSeconds(5), TestContext.CancellationToken);
      Assert.AreEqual("nop", await provider.ReadBaselineAsync(file, default));
    });
  }

  [TestMethod]
  public async Task RepositoryNotificationsFollowExternalGitChangesAsync()
  {
    using var fixture = new TemporaryDirectory();
    var root = Directory.CreateDirectory(Path.Combine(fixture.Path, "repo")).FullName;
    var nested = Directory.CreateDirectory(Path.Combine(root, "nested")).FullName;
    var file = Path.Combine(nested, "tracked.zasm");
    await InitializeRepositoryAsync(root);

    File.WriteAllText(file, "ret");

    await RunGitAsync(root, "add", ".");
    await RunGitAsync(root, "commit", "-m", "Initial");

    await HeadlessTest.RunAsync(async () =>
    {
      IEditorChangeBaselineProvider provider = new global::Zero.Ide.Addins.Git.GitEditorChangeBaseline();
      var first = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
      var second = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
      var calls = 0;

      using var one = provider.WatchBaseline(file, () =>
      {
        calls++;
        first.TrySetResult();
      });

      using var two = provider.WatchBaseline(Path.Combine(root, "another.zasm"), () => second.TrySetResult());
      Assert.IsNotNull(one);
      Assert.IsNotNull(two);
      Assert.IsNull(provider.WatchBaseline(Path.Combine(fixture.Path, "outside.zasm"), () => Assert.Fail()));

      File.WriteAllText(file, "nop");
      await RunGitAsync(root, "add", ".");
      await Task.WhenAll(first.Task, second.Task).WaitAsync(TimeSpan.FromSeconds(5), TestContext.CancellationToken);

      Assert.AreEqual("ret", await provider.ReadBaselineAsync(file, default));

      one.Dispose();
      var before = calls;
      second = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
      await RunGitAsync(root, "commit", "-m", "External commit");
      await second.Task.WaitAsync(TimeSpan.FromSeconds(5), TestContext.CancellationToken);

      Assert.AreEqual(before, calls);
      Assert.AreEqual("nop", await provider.ReadBaselineAsync(file, default));

      second = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
      await RunGitAsync(root, "update-ref", "refs/heads/topic", "HEAD~1");
      await second.Task.WaitAsync(TimeSpan.FromSeconds(5), TestContext.CancellationToken);
      Assert.AreEqual("ret", await provider.ReadBaselineAsync(file, default));
    });
  }

  [TestMethod]
  public async Task StatusBarTracksSelectedProjectAndLiveOptionsAsync()
  {
    using var fixture = new TemporaryDirectory();
    var root = Directory.CreateDirectory(Path.Combine(fixture.Path, "project")).FullName;
    await InitializeRepositoryAsync(root);

    var file = Path.Combine(root, "tracked.zasm");
    File.WriteAllText(file, "ret");

    await RunGitAsync(root, "add", ".");
    await RunGitAsync(root, "commit", "-m", "Initial");
    await RunGitAsync(root, "branch", "upstream");
    await RunGitAsync(root, "branch", "--set-upstream-to=upstream", "topic");
    await RunGitAsync(root, "commit", "--allow-empty", "-m", "Ahead");

    File.WriteAllText(file, "nop");

    await RunGitAsync(root, "add", ".");

    File.WriteAllText(file, "int3");

    using var host = new AddinHost();
    host.Discover(Path.Combine(fixture.Path, "registry"), AppContext.BaseDirectory, Path.Combine(fixture.Path, "packages"));

    await HeadlessTest.RunAsync(async () =>
    {
      using var events = new IdeEventService();
      using var shell = new MainWindowViewModel(new EditorViewModel(), Mock.Of<IEditorDialogService>(), events: events);
      var settings = new IniSettingsService(Path.Combine(fixture.Path, "settings.ini"));
      var context = new AddinContext(shell, events);
      var view = host.CreateStatusBarItems(AddinPath.IdeStatusBarRight, settings, context).OfType<GitStatusBar>().Single();
      var labels = view.Children.OfType<TextBlock>().ToArray();
      var explorer = shell.SolutionExplorer;
      var window = new Window { Content = view, Width = 400, Height = 50 };

      try
      {
        window.Show();
        Dispatcher.UIThread.RunJobs();
        Assert.IsFalse(view.IsVisible);

        var project = WorkspaceNode.CreateGroup(Path.Combine(root, "project.zproj"), "project", []);
        project.IsProject = true;

        var child = new WorkspaceNode(file, false) { ProjectOwner = project };
        project.Children.Add(child);

        var solution = WorkspaceNode.CreateGroup(Path.Combine(fixture.Path, "test.zero"), "solution", [project]);
        solution.IsSolution = true;
        explorer.LoadManifest(solution.Path, solution);

        Assert.IsFalse(view.IsVisible);

        explorer.SelectedNode = project;
        await WaitForAsync(() => view.IsVisible);
        Assert.AreSequenceEqual(["topic", "1", "↓0 / ↑1"], [.. labels.Select(l => l.Text!)]);

        explorer.SelectedNode = child;
        Assert.AreEqual(root, context.ActiveProjectDirectory);

        File.WriteAllText(Path.Combine(root, "extra.zasm"), "ret");
        await WaitForAsync(() => labels[1].Text == "2");
        await RunGitAsync(root, "update-ref", "refs/heads/upstream", "HEAD");
        await WaitForAsync(() => labels[2].Text == "↓0 / ↑0");

        var dialog = new OptionsDialogViewModel(settings, host);
        dialog.OnDialogOpened(new DialogParameters());
        var page = dialog.Categories.Single(c => c.Title == "Version Control").Children.Single(c => c.Title == "Git");
        var fields = ((AddinOptionsViewModel)page.Page).Fields;

        Assert.HasCount(3, fields);

        for (var i = 0; i < fields.Count; i++)
        {
          Assert.IsTrue(fields[i].Definition.IsCheckBox);

          fields[i].Value = "false";
          dialog.CmdApply.Execute();
          Assert.IsFalse(labels[i].IsVisible);
          Assert.AreEqual(i < 2, view.IsVisible);
        }

        fields[0].Value = "true";
        dialog.CmdApply.Execute();
        await WaitForAsync(() => view.IsVisible);

        Assert.IsTrue(labels[0].IsVisible);
        Assert.IsFalse(labels[1].IsVisible);
        Assert.IsFalse(labels[2].IsVisible);
        Assert.IsFalse(view.Children.OfType<PathIcon>().Last().IsVisible);

        await RunGitAsync(root, "checkout", "-b", "branch-only");
        await WaitForAsync(() => labels[0].Text == "branch-only");
        explorer.SelectedNode = solution;

        Assert.IsFalse(view.IsVisible);

        explorer.LoadFolder(root);
        await WaitForAsync(() => view.IsVisible);

        explorer.ClearWorkspace();
        Assert.IsFalse(view.IsVisible);
      }
      finally
      {
        window.Close();
      }
    });

    async Task WaitForAsync(Func<bool> ready)
    {
      var timer = Stopwatch.StartNew();
      while (!ready())
      {
        Assert.IsLessThan(TimeSpan.FromSeconds(8), timer.Elapsed, "Git statistics did not refresh.");
        await Task.Delay(25, TestContext.CancellationToken);
      }
    }
  }

  [TestMethod]
  public void SummaryCountsRenamesAndConflictsOnceAndOrdersBehindBeforeAhead()
  {
    var summary = GitSummary.Parse("# branch.head topic\0# branch.ab +2 -5\0" +
      "2 R. renamed\0? old name\01 MM tracked\0u UU conflict\0? new\0! ignored\0");
    Assert.AreEqual(new GitSummary("topic", 4, 5, 2), summary);
    Assert.AreEqual(new GitSummary("Detached HEAD", 0, null, null), GitSummary.Parse("# branch.head (detached)\0"));
    Assert.IsNull(GitSummary.Parse(""));
  }

  /// <summary>Finds a rendered file row and its input position in the window.</summary>
  /// <param name="window">The headless window containing the tree.</param>
  /// <param name="section">The heading containing the file.</param>
  /// <param name="label">The displayed file label.</param>
  /// <returns>The file row and a point within its label.</returns>
  private static (TreeViewItem Item, Point Position) FindFileRow(Window window, string section, string label)
  {
    Dispatcher.UIThread.RunJobs();
    window.UpdateLayout();

    var item = window
      .GetVisualDescendants()
      .OfType<TreeViewItem>()
      .Single(node => node.DataContext is IdeTreeItem { Label: var name } && name == label &&
        node.FindAncestorOfType<TreeViewItem>()?.DataContext is IdeTreeItem { Label: var group } && group == section);

    var text = item.GetVisualDescendants().OfType<TextBlock>().First(block => block.Text == label);
    return (item, text.TranslatePoint(new Point(5, text.Bounds.Height / 2), window)!.Value);
  }

  /// <summary>
  ///   Initializes a Git repository in the specified directory and appends local configuration for
  ///   user identity, commit signing, and core Git behavior.
  /// </summary>
  /// <remarks>Appends settings to the repository's <c>.git/config</c> file after initialization.</remarks>
  /// <param name="directory">The path to the working directory where the repository is initialized.</param>
  /// <returns>A task that represents the asynchronous initialization operation.</returns>
  private static async Task InitializeRepositoryAsync(string directory)
  {
    await RunGitAsync(directory, "init", "--initial-branch=topic", "--template=");
    File.AppendAllText(Path.Combine(directory, ".git", "config"), """
      [user]
        name = IDE Test
        email = ide@example.invalid
      [commit]
        gpgsign = false
      [core]
        hooksPath = .git/no-hooks
        autocrlf = false
        fsmonitor = false

      """);
  }

  /// <summary>Double-clicks a rendered file leaf and waits for its diff to appear in the document dock.</summary>
  /// <param name="window">The headless window containing the Git tree and document dock.</param>
  /// <param name="section">The section heading containing the leaf.</param>
  /// <param name="label">The displayed file label.</param>
  /// <param name="leftTitle">The left side heading identifying the expected comparison.</param>
  /// <returns>The docked document displaying the selected file's comparison.</returns>
  private static async Task<AddinDiffDocument> OpenDiffAsync(Window window, string section, string label, string leftTitle)
  {
    var (_, point) = FindFileRow(window, section, label);

    for (var i = 0; i < 2; i++)
    {
      window.MouseDown(point, MouseButton.Left);
      window.MouseUp(point, MouseButton.Left);
    }

    var timer = Stopwatch.StartNew();
    while (timer.Elapsed < TimeSpan.FromSeconds(10))
    {
      window.UpdateLayout();
      if (window.GetVisualDescendants()
                .OfType<AddinDiffView>()
                .FirstOrDefault(view => view.IsEffectivelyVisible)?.DataContext is AddinDiffDocument diff && diff.Diff.LeftTitle == leftTitle)
        return diff;

      await Task.Delay(20);
    }

    Assert.Fail($"No visible diff opened with heading '{leftTitle}'.");
    return null!;
  }

  /// <summary>Runs a Git command in an isolated test repository.</summary>
  /// <param name="directory">The temporary repository directory.</param>
  /// <param name="arguments">The Git arguments to execute.</param>
  /// <returns>The command's standard output.</returns>
  private static async Task<string> RunGitAsync(string directory, params string[] arguments)
  {
    var start = new ProcessStartInfo("git")
    {
      WorkingDirectory = directory,
      UseShellExecute = false,
      RedirectStandardError = true,
      RedirectStandardOutput = true,
    };

    foreach (var argument in arguments)
      start.ArgumentList.Add(argument);

    using var process = Process.Start(start)!;
    var error = process.StandardError.ReadToEndAsync();
    var output = process.StandardOutput.ReadToEndAsync();
    await process.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(10));

    Assert.AreEqual(0, process.ExitCode, await error);
    return await output;
  }

  /// <summary>Uses a rendered file row's context menu and waits for the updated staged count.</summary>
  /// <param name="window">The headless window containing the tree.</param>
  /// <param name="panel">The panel receiving the refreshed Git status.</param>
  /// <param name="section">The heading containing the selected file.</param>
  /// <param name="label">The displayed file label.</param>
  /// <param name="action">The expected action in the menu.</param>
  /// <param name="expectedSection">The new staged heading.</param>
  private static async Task UseGitMenuAsync(Window window, AddinTreePanel panel, string section, string label, string action,
    string expectedSection)
  {
    var (item, point) = FindFileRow(window, section, label);

    window.MouseDown(point, MouseButton.Right);
    window.MouseUp(point, MouseButton.Right);
    Dispatcher.UIThread.RunJobs();

    var menu = item.ContextMenu;
    Assert.IsNotNull(menu);
    Assert.IsTrue(menu.IsOpen);

    var entry = (MenuItem)menu.Items.Single()!;
    Assert.AreEqual(action, entry.Header);

    entry.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
    menu.Close();

    var timer = Stopwatch.StartNew();
    while (panel.Items.FirstOrDefault()?.Label != expectedSection && timer.Elapsed < TimeSpan.FromSeconds(10))
      await Task.Delay(20);

    Assert.AreEqual(expectedSection, panel.Items.FirstOrDefault()?.Label, panel.Text);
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
}
