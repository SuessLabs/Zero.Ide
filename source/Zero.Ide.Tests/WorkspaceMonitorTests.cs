// Copyright Xeno Innovations, Inc. 2026
// See the LICENSE file in the project root for more information.

using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Prism.Commands;
using Zero.Ide.Addins;
using Zero.Ide.Tests.Helpers;
using Zero.Ide.ViewModels.Workspace;

namespace Zero.Ide.Tests;

/// <summary>Exercises live explorer updates through real filesystem notifications on the UI dispatcher.</summary>
[TestClass]
[DoNotParallelize]
public class WorkspaceMonitorTests
{
  /// <summary>Gets the test cancellation token and diagnostics.</summary>
  public TestContext TestContext { get; set; }

  /// <summary>Checks rapid moves and writes while an IDE command is running.</summary>
  /// <returns>A task that completes after all deferred updates have been applied.</returns>
  [TestMethod]
  public async Task BurstDuringWorkspaceCommandPreservesUnchangedRowsAsync() =>
    await HeadlessTest.RunAsync(async () =>
    {
      using var folder = new TemporaryDirectory();
      var busy = true;
      var explorer = new SolutionExplorerViewModel(new DelegateCommand(() => { }), _ => Task.CompletedTask)
      {
        IsWorkspaceBusy = () => busy,
      };
      var original = Directory.CreateDirectory(Path.Combine(folder.Path, "original"));
      Directory.CreateDirectory(Path.Combine(folder.Path, "stable"));
      try
      {
        explorer.LoadFolder(folder.Path);
        var root = explorer.Roots.Single();
        await root.LoadChildrenAsync();

        var unchanged = root.Children.Single(n => n.Name == "stable");
        explorer.SelectedNode = unchanged;

        foreach (var child in root.Children)
        {
          child.IsExpanded = true;
          await child.LoadChildrenAsync();
        }

        original.MoveTo(Path.Combine(folder.Path, "renamed"));
        for (var i = 0; i < 20; i++)
        {
          var temp = Path.Combine(folder.Path, $"test{i}.tmp");
          File.WriteAllText(temp, "");
          if (i % 2 == 0)
            File.Move(temp, Path.ChangeExtension(temp, ".txt"));
          else
            File.Delete(temp);
        }

        await Task.Delay(250, TestContext.CancellationToken);
        Assert.HasCount(2, root.Children);
        busy = false;
        await UntilAsync(() => root.Children.Count == 12 && root.Children.Any(n => n.Name == "renamed"));
        Assert.AreSame(unchanged, explorer.SelectedNode);
        Assert.IsTrue(unchanged.IsExpanded);
        CollectionAssert.AreEquivalent(Directory.GetFileSystemEntries(folder.Path), root.Children.Select(n => n.Path).ToArray());
      }
      finally
      {
        explorer.ClearWorkspace();
      }
    });

  /// <summary>Checks external changes across visible, excluded and lazily loaded project folders.</summary>
  /// <param name="name">Manifest selecting the project binding.</param>
  /// <param name="entry">Startup declaration.</param>
  /// <param name="file">Buildable source filename.</param>
  /// <returns>A task that completes after the disk changes appear without manual refresh.</returns>
  [TestMethod]
  [DataRow("App.zproj", "<Entry Path='main.zasm'/>", "new.zasm")]
  [DataRow("App.nsisproj", "<Startup>main.nsi</Startup>", "new.nsi")]
  public async Task ProjectTracksExternalChangesAsync(string name, string entry, string file) =>
    await HeadlessTest.RunAsync(async () =>
    {
      using var folder = new TemporaryDirectory();
      var manifest = Path.Combine(folder.Path, name);
      var xml = $"<Project>{entry}<ItemGroup><None Remove='hidden/**;**/*.tmp'/></ItemGroup></Project>";

      File.WriteAllText(manifest, xml);

      var src = Directory.CreateDirectory(Path.Combine(folder.Path, "src")).FullName;
      var explorer = CreateExplorer();
      var root = AddinHost.Default.Workspaces.Load(manifest).Root;
      explorer.LoadManifest(manifest, root);

      try
      {
        var source = root.Children.Single(n => n.Path == src);
        source.IsExpanded = true;
        await source.LoadChildrenAsync();
        explorer.SelectedNode = source;

        var hidden = Directory.CreateDirectory(Path.Combine(folder.Path, "hidden")).FullName;
        var ignored = Path.Combine(src, "ignored.tmp");
        File.WriteAllText(ignored, "");

        var path = Path.Combine(folder.Path, file);
        File.WriteAllText(path, "source");
        await UntilAsync(() => root.Children.Any(n => n.Path == path));

        Assert.DoesNotContain(n => n.Path == hidden, root.Children);
        Assert.AreEqual(name == "App.nsisproj", root.Children.Single(n => n.Path == path).CanBeStartupFile);

        var moved = Path.Combine(src, file);
        File.Move(path, moved);
        await UntilAsync(() => source.Children.Any(n => n.Path == moved) && root.Children.All(n => n.Path != path));
        Assert.AreSame(root, source.Children.Single().ProjectOwner);
        Assert.IsFalse(root.ProjectFiles!.ContainsKey(path));
        Assert.AreSame(source, explorer.SelectedNode);
        Assert.IsTrue(source.IsExpanded);

        var renamed = Path.Combine(src, "renamed.txt");
        File.Move(moved, renamed);
        await UntilAsync(() => source.Children.Any(n => n.Path == renamed));
        Assert.IsFalse(source.Children.Single().CanBeStartupFile);

        File.Move(renamed, Path.Combine(hidden, "renamed.txt"));
        await UntilAsync(() => source.Children.Count == 0);

        File.Move(ignored, moved);
        await UntilAsync(() => source.Children.Any(n => n.Path == moved));

        File.Delete(moved);
        await UntilAsync(() => source.Children.Count == 0);

        var added = Directory.CreateDirectory(Path.Combine(folder.Path, "added")).FullName;
        File.WriteAllText(Path.Combine(added, "nested.txt"), "");
        await UntilAsync(() => root.Children.Any(n => n.Path == added));

        var nested = root.Children.Single(n => n.Path == added);
        await nested.LoadChildrenAsync();
        Assert.AreSame(root, nested.Children.Single().ProjectOwner);

        var target = Path.Combine(src, "target");
        Directory.Move(added, target);
        await UntilAsync(() => source.Children.Any(n => n.Path == target) && root.Children.All(n => n.Path != added));

        var destination = source.Children.Single();
        await destination.LoadChildrenAsync();

        explorer.SelectedNode = destination.Children.Single();
        Directory.Delete(target, true);
        await UntilAsync(() => source.Children.Count == 0);

        Assert.AreSame(source, explorer.SelectedNode);
        Assert.AreEqual(xml, File.ReadAllText(manifest));
      }
      finally
      {
        explorer.ClearWorkspace();
      }
    });

  /// <summary>Checks independent membership for projects sharing the same physical directory.</summary>
  /// <returns>A task that completes when both projects show the expected files.</returns>
  [TestMethod]
  public async Task SharedSolutionDirectoryHonorsEachProjectAsync() =>
    await HeadlessTest.RunAsync(async () =>
    {
      using var folder = new TemporaryDirectory();
      var solution = Path.Combine(folder.Path, "App.zero");

      File.WriteAllText(solution, "<Solution><Folder Name='Apps'><Project Path='A.zproj'/><Project Path='B.nsisproj'/></Folder></Solution>");
      File.WriteAllText(Path.Combine(folder.Path, "A.zproj"), "<Project><Entry Path='app.zasm'/><ItemGroup><None Remove='*.txt'/></ItemGroup></Project>");
      File.WriteAllText(Path.Combine(folder.Path, "B.nsisproj"), "<Project><Startup>setup.nsi</Startup></Project>");

      var explorer = CreateExplorer();
      var root = AddinHost.Default.Workspaces.Load(solution).Root;
      explorer.LoadManifest(solution, root);

      try
      {
        var projects = root.Children.Single().Children;
        File.WriteAllText(Path.Combine(folder.Path, "data.txt"), "");
        File.WriteAllText(Path.Combine(folder.Path, "shared.png"), "");

        await UntilAsync(() => projects.All(p => p.Children.Any(n => n.Name == "shared.png")) &&
          projects[1].Children.Any(n => n.Name == "data.txt"));

        Assert.DoesNotContain(n => n.Name == "data.txt", projects[0].Children);
        Assert.IsTrue(projects[0].IsStartupProject);
      }
      finally
      {
        explorer.ClearWorkspace();
      }
    });

  /// <summary>Checks folder renames and cancellation of queued changes when switching workspaces.</summary>
  /// <returns>A task that completes after a second loose workspace receives its own events.</returns>
  [TestMethod]
  public async Task SwitchingFoldersStopsOldMonitorAsync() =>
    await HeadlessTest.RunAsync(async () =>
    {
      using var first = new TemporaryDirectory();
      using var second = new TemporaryDirectory();
      var explorer = CreateExplorer();
      try
      {
        explorer.LoadFolder(first.Path);
        var old = explorer.Roots.Single();
        await old.LoadChildrenAsync();

        var directory = Directory.CreateDirectory(Path.Combine(first.Path, "before"));
        await UntilAsync(() => old.Children.Any(n => n.Name == "before"));

        directory.MoveTo(Path.Combine(first.Path, "after"));
        await UntilAsync(() => old.Children.Count == 1 && old.Children[0].Name == "after");

        File.WriteAllText(Path.Combine(first.Path, "queued.txt"), "");
        explorer.LoadFolder(second.Path);
        var current = explorer.Roots.Single();
        await current.LoadChildrenAsync();

        File.WriteAllText(Path.Combine(first.Path, "obsolete.txt"), "");
        File.WriteAllText(Path.Combine(second.Path, "current.txt"), "");

        await UntilAsync(() => current.Children.Any(n => n.Name == "current.txt"));

        Assert.AreEqual("after", old.Children.Single().Name);
        Assert.AreEqual("current.txt", current.Children.Single().Name);
      }
      finally
      {
        explorer.ClearWorkspace();
      }
    });

  /// <summary>Creates an explorer with no file dialogs or editor callbacks.</summary>
  /// <returns>The standalone explorer under test.</returns>
  private static SolutionExplorerViewModel CreateExplorer() =>
    new(new DelegateCommand(() => { }), _ => Task.CompletedTask);

  /// <summary>Allows the UI dispatcher to process watcher events until the expected change appears.</summary>
  /// <param name="condition">Condition evaluated on the UI thread.</param>
  /// <param name="description">Source expression used for timeout diagnostics.</param>
  /// <returns>A task that completes when the condition holds.</returns>
  private async Task UntilAsync(Func<bool> condition,
    [System.Runtime.CompilerServices.CallerArgumentExpression(nameof(condition))] string description = "")
  {
    var start = System.Diagnostics.Stopwatch.StartNew();
    while (!condition())
    {
      if (start.Elapsed > TimeSpan.FromSeconds(6))
        Assert.Fail($"Timed out waiting for {description}");

      await Task.Delay(20, TestContext.CancellationToken);
    }
  }
}
