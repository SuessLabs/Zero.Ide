// Copyright 2026-2027 Xeno Innovations, Inc.
// See the LICENSE file in the project root for more information.
// File: WorkspaceSessionTests.cs

using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Dock.Avalonia.Controls;
using Dock.Model.Core;
using Moq;
using Zero.Ide.Services.Dialogs;
using Zero.Ide.Services.Workspace;
using Zero.Ide.Tests.Helpers;
using Zero.Ide.ViewModels;
using Zero.Ide.ViewModels.Editor;
using Zero.Ide.Views.Editor;

namespace Zero.Ide.Tests;

/// <summary>Exercises restart, crash and external file changes against real local files.</summary>
[TestClass]
[DoNotParallelize]
public class WorkspaceSessionTests
{
  /// <summary>Checks clean reloads, conflict prompts, missing files and changes after a declined reload.</summary>
  [TestMethod]
  public async Task ExternalChangesAsync() =>
    await HeadlessTest.RunAsync(async () =>
  {
    using var fixture = new TemporaryDirectory();
    var dialogs = Dialogs();
    var path = Path.Combine(fixture.Path, "main.zasm");
    File.WriteAllText(path, "a\nb\nc");

    using var shell = Create(fixture, dialogs);
    await shell.OpenWorkspaceFileAsync(path);
    shell.Editor.CaretLine = 3;
    File.WriteAllText(path, "shorter");
    await shell.CheckExternalChangesAsync(true);

    Assert.AreEqual("shorter", shell.Editor.Text);
    Assert.AreEqual(1, shell.Editor.CaretLine);
    Assert.IsFalse(shell.Editor.IsModified);

    shell.Editor.Text = "keep";
    File.WriteAllText(path, "another");
    dialogs.Setup(d => d.ConfirmReloadAsync(path)).ReturnsAsync(false);
    await shell.CheckExternalChangesAsync(true);
    await shell.CheckExternalChangesAsync(true);

    dialogs.Verify(d => d.ConfirmReloadAsync(path), Times.Once);
    Assert.AreEqual("keep", shell.Editor.Text);

    shell.CmdSave.Execute();
    await WaitAsync(shell);
    Assert.AreEqual("another", File.ReadAllText(path));

    dialogs.Setup(d => d.ConfirmReloadAsync(path)).ReturnsAsync(true);
    File.WriteAllText(path, "latest");
    await shell.CheckExternalChangesAsync(true);
    Assert.AreEqual("latest", shell.Editor.Text);
    Assert.IsFalse(shell.Editor.IsModified);

    File.Delete(path);
    await shell.CheckExternalChangesAsync(true);
    Assert.AreEqual("latest", shell.Editor.Text);
    Assert.IsTrue(shell.Editor.IsModified);
  });

  /// <summary>Simulates an abandoned instance without allowing a second instance to steal a live journal.</summary>
  [TestMethod]
  public async Task RecoversDraftsWithoutOverwritingDiskAsync() =>
    await HeadlessTest.RunAsync(async () =>
  {
    using var fixture = new TemporaryDirectory();
    var dialogs = Dialogs();
    dialogs.Setup(d => d.ConfirmRecoveryAsync(It.IsAny<string>())).ReturnsAsync(true);
    var path = Path.Combine(fixture.Path, "main.zasm");
    File.WriteAllText(path, "saved");
    using (var original = Create(fixture, dialogs))
    {
      original.Editor.Text = "unsaved scratch";
      await original.OpenWorkspaceFileAsync(path);

      original.Editor.Text = "draft";
      await original.CheckpointAsync();

      using var concurrent = Create(fixture, dialogs);
      await concurrent.StartSessionAsync();
      dialogs.Verify(d => d.ConfirmRecoveryAsync(It.IsAny<string>()), Times.Never);
    }

    File.WriteAllText(path, "external");
    using var recovered = Create(fixture, dialogs);
    await recovered.StartSessionAsync();

    Assert.Contains(d => d.File == null && d.Editor.Text == "draft" && d.IsModified, recovered.Documents, recovered.Status);
    Assert.Contains(d => d.File == null && d.Editor.Text == "unsaved scratch" && d.IsModified, recovered.Documents);
    Assert.AreEqual("external", File.ReadAllText(path));

    dialogs.Setup(d => d.ConfirmSaveAsync(It.IsAny<string>())).ReturnsAsync(SaveChangesChoice.Cancel);
    Assert.IsFalse(await recovered.CanCloseAsync());

    dialogs.Setup(d => d.ConfirmSaveAsync(It.IsAny<string>())).ReturnsAsync(SaveChangesChoice.Discard);
    Assert.IsTrue(await recovered.CanCloseAsync());
    Assert.IsEmpty(Directory.GetFiles(Path.Combine(fixture.Path, "sessions"), "recovery-*.json"));
  });

  /// <summary>Verifies a recovered edit is bound to its unchanged original, then retired on explicit discard.</summary>
  [TestMethod]
  public async Task RecoveryRespectsSaveAndDiscardAsync() =>
    await HeadlessTest.RunAsync(async () =>
  {
    using var fixture = new TemporaryDirectory();
    var dialogs = Dialogs();
    var path = Path.Combine(fixture.Path, "sample.zasm");
    File.WriteAllText(path, "disk");
    using (var original = Create(fixture, dialogs))
    {
      await original.OpenWorkspaceFileAsync(path);
      original.Editor.Text = "unsaved";
      await original.CheckpointAsync();
    }

    dialogs.Setup(d => d.ConfirmRecoveryAsync(It.IsAny<string>())).ReturnsAsync(true);
    using var shell = Create(fixture, dialogs);
    await shell.StartSessionAsync();

    Assert.AreEqual("unsaved", shell.Editor.Text, shell.Status);
    Assert.AreEqual(path, shell.Editor.LocalFilePath);
    Assert.IsTrue(shell.Editor.IsModified);
    Assert.AreEqual("disk", File.ReadAllText(path));

    shell.CmdSave.Execute();
    await WaitAsync(shell);

    Assert.AreEqual("unsaved", File.ReadAllText(path));
    Assert.IsEmpty(Directory.GetFiles(Path.Combine(fixture.Path, "sessions"), "recovery-*.json"));

    shell.Editor.Text = "discard";
    await shell.CheckpointAsync();
    dialogs.Setup(d => d.ConfirmSaveAsync(It.IsAny<string>())).ReturnsAsync(SaveChangesChoice.Discard);
    Assert.IsTrue(await shell.CloseDocumentAsync(shell.ActiveDocument!));
    Assert.IsEmpty(Directory.GetFiles(Path.Combine(fixture.Path, "sessions"), "recovery-*.json"));
  });

  /// <summary>Checks migration, cache reset and regeneration after a damaged checkpoint.</summary>
  [TestMethod]
  public async Task ResetsProjectCacheAsync()
  {
    using var fixture = new TemporaryDirectory();
    using var store = new WorkspaceStateStore(Path.Combine(fixture.Path, "sessions"));
    var path = Path.Combine(fixture.Path, "App.zproj");
    var clean = new RecoveryState(null, []);

    await store.SaveAsync(new WorkspaceState(path, "Release", [], null, [], null), clean);
    var migrated = await store.LoadAsync(path, true);

    Assert.IsNotNull(migrated);

    await store.SaveAsync(migrated with { Configuration = "Debug" }, clean);
    var layout = Path.Combine(fixture.Path, ".zide", "layout.json");
    File.Delete(layout);
    Assert.IsNull(await store.LoadAsync(path, true));

    await store.SaveAsync(migrated with { Configuration = "Debug" }, clean);
    Assert.AreEqual("Debug", (await store.LoadAsync(path, true))?.Configuration);

    File.WriteAllText(layout, "{");
    Assert.IsNull(await store.LoadAsync(path, true));

    await store.SaveAsync(migrated, clean);
    Assert.AreEqual("Release", (await store.LoadAsync(path, true))?.Configuration);
  }

  /// <summary>Reopens a solution with moved tools, the selected configuration and document locations.</summary>
  [TestMethod]
  public async Task RestoresSolutionAsync() =>
    await HeadlessTest.RunAsync(async () =>
  {
    using var fixture = new TemporaryDirectory();
    var solution = Path.Combine(fixture.Path, "App.zero");
    var entry = Path.Combine(fixture.Path, "main.zasm");
    var nested = Directory.CreateDirectory(Path.Combine(fixture.Path, "src")).FullName;
    var header = Path.Combine(nested, "other.zh");

    File.WriteAllText(solution, """<Solution><Project Path="App.zproj"/></Solution>""");
    File.WriteAllText(Path.Combine(fixture.Path, "App.zproj"), """<Project><Entry Path="main.zasm"/></Project>""");
    File.WriteAllText(entry, string.Join('\n', Enumerable.Repeat("test line", 150)));
    File.WriteAllText(header, "other");

    var dialogs = Dialogs();

    using (var shell = Create(fixture, dialogs))
    {
      await shell.OpenWorkspaceFileAsync(solution);

      var folder = shell.SolutionExplorer.Roots.Single().Children.Single().Children.Single(n => n.Path == nested);
      folder.IsExpanded = true;

      await folder.LoadChildrenAsync();
      await shell.OpenWorkspaceFileAsync(entry);

      shell.Editor.RestorePosition(new EditorPosition(44, 4, 0, 510));
      await shell.OpenWorkspaceFileAsync(header);

      shell.DockFactory.Activate(shell.Documents.Single(d => d.Editor.FileName == "main.zasm"));
      shell.BuildConfiguration = "Release";
      shell.CmdFindResults.Execute();
      shell.DockFactory.MoveDockable((IDock)shell.FindResults.Owner!, (IDock)shell.SolutionExplorer.Owner!,
        shell.FindResults, shell.SolutionExplorer);

      shell.DockFactory.PinDockable(shell.Output);

      Assert.IsTrue(shell.DockFactory.IsDockablePinned(shell.Output, shell.Layout));
      ((IDockable)shell.SolutionExplorer.Owner!).Proportion = 0.32;
      Assert.IsTrue(await shell.CanCloseAsync());
    }

    var metadata = Path.Combine(fixture.Path, ".zide");
    var lines = File.ReadAllLines(Path.Combine(metadata, "layout.json"));
    Assert.AreEqual("  \"App.zero\": {", lines[1]);
    Assert.IsTrue(lines.Contains("    \"Configuration\": \"Release\","));
    Assert.IsTrue(File.GetAttributes(metadata).HasFlag(FileAttributes.Hidden));

    using var restored = Create(fixture, dialogs);
    var window = new Window
    {
      Width = 1100,
      Height = 760,
      Content = new DockControl { Layout = restored.Layout, Factory = restored.DockFactory, InitializeFactory = false, InitializeLayout = false },
    };

    try
    {
      window.Show();
      await restored.OpenWorkspaceFileAsync(solution);
      window.UpdateLayout();
      Dispatcher.UIThread.RunJobs();
      window.UpdateLayout();

      Assert.AreEqual("Release", restored.BuildConfiguration, restored.Status);
      Assert.AreSequenceEqual(new[] { "main.zasm", "other.zh" }, restored.Documents.Select(d => d.Editor.FileName).ToArray(), restored.Status);
      Assert.AreEqual("main.zasm", restored.Editor.FileName);
      Assert.IsTrue(restored.SolutionExplorer.Roots.Single().Children.Single().Children.Single(n => n.Path == nested).IsExpanded);
      Assert.AreSame(restored.SolutionExplorer.Owner, restored.FindResults.Owner, restored.Status);
      Assert.AreEqual(0.32, restored.SolutionExplorer.Owner!.Proportion, 0.01);

      var editor = window.GetVisualDescendants().OfType<EditorView>().Single(view => view.IsEffectivelyVisible).Editor;
      Assert.AreEqual(44, editor.TextArea.Caret.Line);
      Assert.AreEqual(4, editor.TextArea.Caret.Column);
      Assert.IsGreaterThan(0d, editor.TextArea.TextView.VerticalOffset);
      Assert.IsTrue(restored.DockFactory.IsDockablePinned(restored.Output, restored.Layout), restored.Status);

      restored.DockFactory.SetDebuggerVisible(true);
      Assert.IsNotNull(restored.Debugger.Owner);

      restored.DockFactory.SetDebuggerVisible(false);
      restored.DockFactory.Activate(restored.Documents[1]);
      Dispatcher.UIThread.RunJobs();

      restored.DockFactory.Activate(restored.Documents[0]);
      Dispatcher.UIThread.RunJobs();
      Assert.AreEqual(44, restored.Editor.CaretLine);

      restored.CmdCloseSolution.Execute();
      await WaitAsync(restored);
      Assert.IsEmpty(restored.Documents);

      await restored.OpenWorkspaceFileAsync(solution);
      Assert.HasCount(2, restored.Documents, restored.Status);
    }
    finally
    {
      restored.DockFactory.ApproveApplicationClose();
      window.Close();
    }
  });

  /// <summary>Restores standalone project tabs and configuration from the disposable project cache.</summary>
  [TestMethod]
  public async Task RestoresStandaloneProjectAsync() =>
    await HeadlessTest.RunAsync(async () =>
  {
    using var fixture = new TemporaryDirectory();
    var project = Path.Combine(fixture.Path, "App.zproj");
    var entry = Path.Combine(fixture.Path, "main.zasm");
    var metadata = Path.Combine(fixture.Path, ".zide");

    File.WriteAllText(project, """<Project><Entry Path="main.zasm"/></Project>""");
    File.WriteAllText(entry, "first\nsecond");
    var dialogs = Dialogs();

    using (var shell = Create(fixture, dialogs))
    {
      await shell.OpenWorkspaceFileAsync(project);
      await shell.OpenWorkspaceFileAsync(entry);
      shell.Editor.CaretLine = 2;
      shell.CmdToggleBookmark.Execute();
      shell.BuildConfiguration = "Release";
      Assert.IsTrue(await shell.CanCloseAsync());
    }

    Assert.AreEqual("  \"App.zproj\": {", File.ReadAllLines(Path.Combine(metadata, "layout.json"))[1]);
    using (var restored = Create(fixture, dialogs))
    {
      await restored.OpenWorkspaceFileAsync(project);
      Assert.AreEqual("Release", restored.BuildConfiguration, restored.Status);
      Assert.AreEqual(entry, restored.Editor.LocalFilePath);
      Assert.AreEqual(2, restored.Editor.CaretLine);
      Assert.IsTrue(restored.Editor.HasBookmark(2));
      Assert.IsFalse(restored.SolutionExplorer.Roots.Single().Children.Any(node => node.Path == metadata));
    }
  });

  /// <summary>Preserves independent sessions for solutions sharing one metadata folder.</summary>
  [TestMethod]
  public async Task SiblingSolutionsAsync()
  {
    using var fixture = new TemporaryDirectory();
    using var store = new WorkspaceStateStore(Path.Combine(fixture.Path, "sessions"));

    var first = new WorkspaceState(Path.Combine(fixture.Path, "App.zero"), "Debug", [], null, [], null, true);
    var second = first with { Path = Path.Combine(fixture.Path, "Tools.zero"), Configuration = "Release" };
    var clean = new RecoveryState(null, []);

    await store.SaveAsync(first, clean);
    await store.SaveAsync(second, clean);

    Assert.AreEqual("Debug", (await store.LoadAsync(first.Path, true))?.Configuration);
    Assert.AreEqual("Release", (await store.LoadAsync(second.Path, true))?.Configuration);
    Assert.IsFalse(Directory.Exists(Path.Combine(fixture.Path, "sessions")));
  }

  /// <summary>Creates an isolated workspace for one simulated IDE process.</summary>
  /// <param name="fixture">Temporary profile.</param>
  /// <param name="dialogs">Mock storage and prompts.</param>
  private static MainWindowViewModel Create(TemporaryDirectory fixture, Mock<IEditorDialogService> dialogs) =>
    new(new EditorViewModel(), dialogs.Object, workspaceState: new WorkspaceStateStore(Path.Combine(fixture.Path, "sessions")));

  /// <summary>Creates a dialog mock backed by real local storage.</summary>
  private static Mock<IEditorDialogService> Dialogs()
  {
    var dialogs = new Mock<IEditorDialogService>();
    dialogs.Setup(d => d.GetLocalFileAsync(It.IsAny<string>()))
           .ReturnsAsync((string path) => LocalTestFile.Create(path).Object);

    return dialogs;
  }

  /// <summary>Waits for an asynchronous shell command to finish.</summary>
  /// <param name="shell">Shell running the command.</param>
  private static async Task WaitAsync(MainWindowViewModel shell)
  {
    for (var i = 0; i < 250 && shell.IsBusy; i++)
      await Task.Delay(10);

    Assert.IsFalse(shell.IsBusy);
  }
}
