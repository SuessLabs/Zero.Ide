// Copyright Xeno Innovations, Inc. 2026
// See the LICENSE file in the project root for more information.

using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Avalonia.Platform.Storage;
using Dock.Model.Controls;
using Dock.Model.Core;
using Moq;
using Prism.Commands;
using Zero.Ide.Core.Models;
using Zero.Ide.Core.Services;
using Zero.Ide.Docking;
using Zero.Ide.Models;
using Zero.Ide.Services.Build;
using Zero.Ide.Services.Dialogs;
using Zero.Ide.Services.Workspace;
using Zero.Ide.Tests.Helpers;
using Zero.Ide.ViewModels;
using Zero.Ide.ViewModels.Editor;

namespace Zero.Ide.Tests;

[TestClass]
public class DockingTests
{
  [TestMethod]
  public async Task ApplicationCloseApprovalDoesNotRepromptFloatingWindowsAsync()
  {
    var dialogs = CreateDialogs();
    dialogs.Setup(d => d.ConfirmSaveAsync(It.IsAny<string>())).ReturnsAsync(SaveChangesChoice.Discard);

    var shell = CreateShell(dialogs);
    shell.Editor.Text = "unsaved";
    Assert.IsTrue(await shell.CanCloseAsync());

    var window = new Mock<IDockWindow>();
    window.SetupGet(item => item.Layout).Returns(shell.Layout);
    window.Setup(item => item.OnClose()).Returns(true);
    Assert.IsTrue(shell.DockFactory.OnWindowClosing(window.Object));

    dialogs.Verify(d => d.ConfirmSaveAsync("Untitled"), Times.Once);
  }

  [TestMethod]
  public async Task BuildUsesCapturedActiveTabEvenIfSelectionChangesWhileSavingAsync() =>
    await HeadlessTest.RunAsync(async () =>
    {
      using var first = new TestFile("first.zasm", "first");
      using var second = new TestFile("second.zasm", "second");

      var dialogs = CreateDialogs();
      dialogs.Setup(d => d.OpenFilesAsync()).ReturnsAsync([first.File.Object, second.File.Object]);

      var settings = new Mock<ISettingsService>();
      settings.SetupGet(s => s.Ide).Returns(IdeSettings.Default);
      settings.Setup(s => s.ReadAddinOptions("Compiler")).Returns(new Dictionary<string, string> { ["Path"] = "compiler" });

      var compiler = new Mock<ICompilerService>();
      compiler
        .Setup(c => c.BuildAsync("compiler", first.File.Object.Path.LocalPath, "Debug", false))
        .ReturnsAsync(new CompilerResult(0, "Compiled first", "first.exe"));

      var shell = new MainWindowViewModel(new EditorViewModel(settings.Object), dialogs.Object, settings.Object, compiler.Object);
      await RunAsync(shell, shell.CmdOpen);

      var firstTab = shell.Documents.Single(document => document.File == first.File.Object);
      var secondTab = shell.Documents.Single(document => document.File == second.File.Object);

      shell.DockFactory.Activate(firstTab);
      firstTab.Editor.Text = "unsaved first";

      var firstPath = first.File.Object.Path;
      first.File.SetupGet(f => f.Path).Returns(() =>
      {
        if (shell.IsBusy && ReferenceEquals(shell.ActiveDocument, firstTab))
          shell.DockFactory.Activate(secondTab);
        return firstPath;
      });

      await RunAsync(shell, shell.CmdBuild);
      Assert.AreSame(secondTab, shell.ActiveDocument);

      compiler.Verify(c => c.BuildAsync("compiler", first.File.Object.Path.LocalPath, "Debug", false), Times.Once);
      Assert.AreEqual("unsaved first", first.WrittenText);
      Assert.AreEqual("second", secondTab.Editor.Text);
      Assert.IsFalse(firstTab.Editor.IsModified);
    });

  [TestMethod]
  public async Task CancelledSaveOrWriteFailureKeepsTabOpenAsync() =>
    await HeadlessTest.RunAsync(async () =>
    {
      var dialogs = CreateDialogs();

      dialogs
        .Setup(d => d.ConfirmSaveAsync(It.IsAny<string>()))
        .ReturnsAsync(SaveChangesChoice.Save);

      dialogs
        .Setup(d => d.SaveFileAsync(It.IsAny<string>()))
        .ReturnsAsync((IStorageFile?)null);

      var shell = CreateShell(dialogs);
      shell.Editor.Text = "dirty";

      var document = shell.ActiveDocument!;
      Assert.IsFalse(await shell.CloseDocumentAsync(document));

      using var file = new TestFile("failed.zasm");
      file.SetReadOnly(true);

      dialogs
        .Setup(d => d.SaveFileAsync(It.IsAny<string>()))
        .ReturnsAsync(file.File.Object);

      Assert.IsFalse(await shell.CloseDocumentAsync(document));
      Assert.Contains(document, shell.Documents);
      Assert.IsTrue(document.Editor.IsModified);
      Assert.IsFalse(shell.IsBusy);
    });

  [TestMethod]
  public async Task ClosedEditorsUnsubscribeFromSharedSettingsAsync()
  {
    var settings = new Mock<ISettingsService>();

    settings.SetupGet(service => service.Ide)
            .Returns(IdeSettings.Default);

    var editor = new EditorViewModel(settings.Object);
    var shell = new MainWindowViewModel(editor, CreateDialogs().Object, settings.Object);
    var notifications = 0;

    editor.PropertyChanged += (_, e) =>
    {
      if (e.PropertyName == nameof(editor.Settings))
        notifications++;
    };

    Assert.IsTrue(await shell.CloseDocumentAsync(shell.ActiveDocument!));

    settings.Raise(service => service.SettingsChanged += null, EventArgs.Empty);
    Assert.AreEqual(0, notifications);
  }

  [TestMethod]
  [DataRow(SaveChangesChoice.Cancel, false)]
  [DataRow(SaveChangesChoice.Discard, true)]
  [DataRow(SaveChangesChoice.Save, true)]
  public async Task ClosingDirtyTabHonorsAllPromptChoicesAsync(SaveChangesChoice choice, bool expected) =>
    await HeadlessTest.RunAsync(async () =>
    {
      using var file = new TestFile("saved.zasm");
      var dialogs = CreateDialogs();

      dialogs.Setup(d => d.ConfirmSaveAsync("Untitled"))
             .ReturnsAsync(choice);

      dialogs.Setup(d => d.SaveFileAsync("Untitled"))
             .ReturnsAsync(file.File.Object);

      var shell = CreateShell(dialogs);
      shell.Editor.Text = "dirty text";
      var document = shell.ActiveDocument!;

      Assert.AreEqual(expected, await shell.CloseDocumentAsync(document));
      Assert.AreEqual(!expected, shell.Documents.Contains(document));

      if (choice == SaveChangesChoice.Save)
        Assert.AreEqual("dirty text", file.WrittenText);

      if (expected)
      {
        Assert.IsFalse(shell.HasActiveDocument);
        Assert.IsFalse(shell.CmdSave.CanExecute());
        Assert.AreEqual("Zero IDE", shell.Title);

        await RunAsync(shell, shell.CmdNew);
        Assert.IsTrue(shell.HasActiveDocument);
      }
    });

  /// <summary>Checks that only workspace tabs close, and only after all prompts have succeeded.</summary>
  /// <param name="solution">Whether the project is nested in a solution or opened directly.</param>
  [TestMethod]
  [DataRow(true)]
  [DataRow(false)]
  public async Task ClosingWorkspaceConfirmsAllOwnedTabsAsync(bool solution) =>
    await HeadlessTest.RunAsync(async () =>
    {
      var fixture = Directory.CreateTempSubdirectory("Zero.Ide.Close-");
      try
      {
        var project = Path.Combine(fixture.FullName, "App.zproj");
        var manifest = Path.Combine(fixture.FullName, "App.zero");

        File.WriteAllText(project, """
<Project>
<Entry Path="main.zasm" />
<File Path="linked/helper.zasm" />
<IncludeDirectory Path="headers" />
<ItemGroup><None Remove="notes.txt;other.zasm;headers-backup/draft.zh" /></ItemGroup>
</Project>
""");

        File.WriteAllText(manifest, """
<Solution>
<Project Path="Other.zproj" />
<Folder Name="Apps"><Project Path="App.zproj" /></Folder>
<File Path="notes.txt" />
</Solution>
""");

        File.WriteAllText(Path.Combine(fixture.FullName, "Other.zproj"), """<Project><Entry Path="other.zasm" /><ItemGroup><None Remove="headers-backup/draft.zh" /></ItemGroup></Project>""");

        TestFile FileAt(string relative) => new(Path.Combine(fixture.FullName, relative));

        var main = FileAt("main.zasm");
        var helper = FileAt("linked/helper.zasm");
        var header = FileAt("headers/nested/constants.zh");
        var notes = FileAt("notes.txt");
        var other = FileAt("other.zasm");
        var unrelated = FileAt("headers-backup/draft.zh");
        var dialogs = CreateDialogs();

        dialogs.Setup(d => d.OpenFilesAsync()).ReturnsAsync(
          [main.File.Object, helper.File.Object, header.File.Object, notes.File.Object, other.File.Object, unrelated.File.Object]);

        using var shell = CreateShell(dialogs);

        var untitled = shell.Documents.Single();
        untitled.Editor.Text = "independent draft";

        await shell.OpenWorkspaceFileAsync(solution ? manifest : project);
        await RunAsync(shell, shell.CmdOpen);

        var tabs = shell.Documents.ToArray();
        tabs[1].Editor.Text = "discard me";
        tabs[2].Editor.Text = "save me";
        tabs[6].Editor.Text = "unrelated draft";

        var welcomeRequests = 0;
        shell.WelcomePageRequested += () => welcomeRequests++;

        dialogs.Setup(d => d.ConfirmSaveAsync("main.zasm")).ReturnsAsync(SaveChangesChoice.Discard);
        dialogs.Setup(d => d.ConfirmSaveAsync("helper.zasm")).ReturnsAsync(SaveChangesChoice.Cancel);
        await RunAsync(shell, shell.CmdCloseSolution);

        Assert.AreSequenceEqual(tabs, shell.Documents.ToArray());
        Assert.IsTrue(tabs[1].IsModified);
        Assert.Contains(shell.SolutionExplorer, Descendants(shell.Layout));
        Assert.AreEqual(0, welcomeRequests);
        Assert.IsTrue(shell.HasBuildTarget);

        dialogs.Setup(d => d.ConfirmSaveAsync("helper.zasm")).ReturnsAsync(SaveChangesChoice.Save);
        helper.SetReadOnly(true);
        await RunAsync(shell, shell.CmdCloseSolution);

        Assert.AreSequenceEqual(tabs, shell.Documents.ToArray());
        Assert.AreEqual(0, welcomeRequests);
        Assert.Contains(shell.SolutionExplorer, Descendants(shell.Layout));

        dialogs.Verify(d => d.ShowMessageAsync(It.IsAny<string>(), It.Is<string>(m => m.Contains("read-only"))), Times.Once);

        helper.SetReadOnly(false);
        await RunAsync(shell, shell.CmdCloseSolution);

        Assert.AreEqual("save me", helper.WrittenText);
        Assert.AreEqual(string.Empty, main.WrittenText);
        Assert.IsEmpty(shell.SolutionExplorer.Roots);
        Assert.AreEqual(1, welcomeRequests);
        Assert.DoesNotContain(shell.SolutionExplorer, Descendants(shell.Layout));
        Assert.DoesNotContain(item => item.Id == "ExplorerDock", Descendants(shell.Layout));
        Assert.AreSequenceEqual(solution
          ? [untitled, tabs[6]]
          : [untitled, tabs[4], tabs[5], tabs[6]],
          shell.Documents.ToArray());

        dialogs.Verify(d => d.ConfirmSaveAsync(It.IsAny<string>()), Times.Exactly(6));
      }
      finally
      {
        fixture.Delete(true);
      }
    });

  [TestMethod]
  public async Task DockCloseAndExplorerRestoreUseSharedLifecycleAsync()
  {
    var dialogs = CreateDialogs();
    var shell = CreateShell(dialogs);
    var first = shell.ActiveDocument!;

    await RunAsync(shell, shell.CmdNew);

    shell.DockFactory.CloseDockable(first);
    Assert.HasCount(1, shell.Documents);

    var remaining = shell.ActiveDocument;
    Assert.DoesNotContain(item => item.Id == "ExplorerDock", Descendants(shell.Layout));
    await RunAsync(shell, shell.CmdShowSolutionExplorer);

    for (var index = 0; index < 3; index++)
    {
      shell.DockFactory.CloseDockable(shell.SolutionExplorer);
      await RunAsync(shell, shell.CmdShowSolutionExplorer);

      Assert.AreSame(remaining, shell.ActiveDocument);
      Assert.ContainsSingle(dockable => ReferenceEquals(dockable, shell.SolutionExplorer), Descendants(shell.Layout));
      Assert.AreNotEqual(true, shell.Layout.HiddenDockables?.Contains(shell.SolutionExplorer));
      Assert.AreEqual(Alignment.Left, ((IToolDock)shell.SolutionExplorer.Owner!).Alignment);
    }
  }

  /// <summary>Opening an add-in or canceling New Project leaves Explorer hidden until a project is created.</summary>
  [TestMethod]
  public async Task ExplorerWaitsForProjectCreationAsync() =>
    await HeadlessTest.RunAsync(async () =>
    {
      var fixture = Directory.CreateTempSubdirectory();
      try
      {
        var path = Path.Combine(fixture.FullName, "App.zproj");
        File.WriteAllText(path, """<Project><Entry Path="main.zasm"/></Project>""");
        var dialogs = CreateDialogs();
        dialogs.SetupSequence(d => d.ShowNewProjectAsync()).ReturnsAsync((string?)null).ReturnsAsync(path);
        using var shell = CreateShell(dialogs);
        var panel = new AddinTextPanel { Id = "Sample", Title = "Sample" };
        shell.DockFactory.ShowAddinPanel(panel);
        await RunAsync(shell, shell.CmdNewProject);
        Assert.IsNull(shell.SolutionExplorer.Owner);
        Assert.Contains(panel, Descendants(shell.Layout));

        await RunAsync(shell, shell.CmdNewProject);
        Assert.AreSame(panel.Owner, shell.SolutionExplorer.Owner);
        Assert.AreSame(shell.SolutionExplorer, ((IToolDock)panel.Owner!).ActiveDockable);
        Assert.ContainsSingle(item => item.Id == "ExplorerDock", Descendants(shell.Layout));

        await RunAsync(shell, shell.CmdCloseSolution);
        Assert.DoesNotContain(shell.SolutionExplorer, Descendants(shell.Layout));
        Assert.AreSame(panel, ((IToolDock)panel.Owner!).ActiveDockable);

        await shell.OpenWorkspaceFileAsync(path);
        Assert.AreSame(panel.Owner, shell.SolutionExplorer.Owner);
        Assert.ContainsSingle(item => item == shell.SolutionExplorer, Descendants(shell.Layout));
      }
      finally
      {
        fixture.Delete(true);
      }
    });

  [TestMethod]
  public async Task GroupCloseCancellationAndApplicationExitCheckEveryDirtyDocumentAsync()
  {
    var dialogs = CreateDialogs();
    var shell = CreateShell(dialogs);

    shell.Editor.Text = "first";
    await RunAsync(shell, shell.CmdNew);
    shell.Editor.Text = "second";

    var documents = shell.Documents.ToArray();
    dialogs.Setup(d => d.ConfirmSaveAsync(documents[0].Editor.FileName))
           .ReturnsAsync(SaveChangesChoice.Discard);

    dialogs.Setup(d => d.ConfirmSaveAsync(documents[1].Editor.FileName))
           .ReturnsAsync(SaveChangesChoice.Cancel);

    Assert.IsFalse(await shell.CloseDocumentsAsync(documents));
    Assert.HasCount(2, shell.Documents);
    Assert.IsFalse(await shell.CanCloseAsync());
    Assert.HasCount(2, shell.Documents);

    dialogs.Verify(d => d.ConfirmSaveAsync(documents[0].Editor.FileName), Times.Exactly(2));
    dialogs.Verify(d => d.ConfirmSaveAsync(documents[1].Editor.FileName), Times.Exactly(2));
  }

  /// <summary>Checks folder tab ownership and save decisions for each kind of workspace switch.</summary>
  /// <param name="target">Folder or manifest to open, or an empty string for File > Close Folder.</param>
  [TestMethod]
  [DataRow("")]
  [DataRow("next")]
  [DataRow("next.zproj")]
  [DataRow("next.zero")]
  public async Task LeavingFolderConfirmsNestedTabsAsync(string target) =>
    await HeadlessTest.RunAsync(async () =>
    {
      var fixture = Directory.CreateTempSubdirectory("Zero.Ide.LeaveFolder-");
      try
      {
        var folder = fixture.CreateSubdirectory("app").FullName;
        var destination = Path.Combine(fixture.FullName, target);
        var closeFolder = target.Length == 0;
        var isFolder = target == "next";
        if (isFolder)
          Directory.CreateDirectory(destination);
        else if (!closeFolder)
          File.WriteAllText(destination, target == "next.zero" ? "<Solution />" : """<Project><Entry Path="next.zasm" /></Project>""");

        var edited = new TestFile(Path.Combine(folder, "src", "nested.zasm"));
        var clean = new TestFile(Path.Combine(folder, "clean.zh"));
        var unrelated = new TestFile(Path.Combine(fixture.FullName, "app-backup", "draft.zasm"));

        var dialogs = CreateDialogs();
        dialogs.Setup(d => d.OpenFilesAsync()).ReturnsAsync([unrelated.File.Object, clean.File.Object, edited.File.Object]);
        dialogs.Setup(d => d.OpenFolderAsync()).ReturnsAsync(folder);

        using var shell = CreateShell(dialogs);

        var welcomeRequests = 0;
        shell.WelcomePageRequested += () => welcomeRequests++;
        await RunAsync(shell, shell.CmdOpenFolder);
        await RunAsync(shell, shell.CmdOpen);

        var tabs = shell.Documents.ToArray();
        tabs[1].Editor.Text = "independent change";
        tabs[3].Editor.Text = "nested change";

        dialogs.Setup(d => d.OpenFolderAsync()).ReturnsAsync(folder + Path.DirectorySeparatorChar);
        await RunAsync(shell, shell.CmdOpenFolder);
        dialogs.Verify(d => d.ConfirmSaveAsync(It.IsAny<string>()), Times.Never);

        var root = shell.SolutionExplorer.Roots.Single();
        dialogs.Setup(d => d.OpenFolderAsync()).ReturnsAsync(destination);
        shell.SolutionExplorer.SelectedNode = new WorkspaceNode(clean.File.Object.Path.LocalPath, false);
        Assert.IsTrue(shell.CmdCloseFolder.CanExecute());
        Task SwitchAsync() => closeFolder
          ? RunAsync(shell, shell.CmdCloseFolder)
          : isFolder ? RunAsync(shell, shell.CmdOpenFolder) : shell.OpenWorkspaceFileAsync(destination);

        dialogs.Setup(d => d.ConfirmSaveAsync("nested.zasm")).ReturnsAsync(SaveChangesChoice.Cancel);
        await SwitchAsync();
        Assert.AreSame(root, shell.SolutionExplorer.Roots.Single());
        Assert.AreSequenceEqual(tabs, shell.Documents.ToArray());

        dialogs.Setup(d => d.ConfirmSaveAsync("nested.zasm")).ReturnsAsync(SaveChangesChoice.Save);
        edited.SetReadOnly(true);
        await SwitchAsync();
        Assert.AreSame(root, shell.SolutionExplorer.Roots.Single());
        Assert.AreSequenceEqual(tabs, shell.Documents.ToArray());

        edited.SetReadOnly(false);
        await SwitchAsync();
        Assert.AreEqual("nested change", edited.WrittenText);
        Assert.AreSequenceEqual(tabs[..2], shell.Documents.ToArray());
        if (closeFolder)
        {
          Assert.IsEmpty(shell.SolutionExplorer.Roots);
          Assert.AreEqual("Closed app", shell.Status);
        }
        else
        {
          Assert.AreEqual(destination, shell.SolutionExplorer.Roots.Single().Path);
        }

        Assert.AreEqual(isFolder, shell.CmdCloseFolder.CanExecute());
        Assert.AreEqual(closeFolder ? 1 : 0, welcomeRequests);
        Assert.AreEqual(!closeFolder, Descendants(shell.Layout).Contains(shell.SolutionExplorer));
        dialogs.Verify(d => d.ConfirmSaveAsync(It.IsAny<string>()), Times.Exactly(3));
      }
      finally
      {
        fixture.Delete(true);
      }
    });

  [TestMethod]
  public async Task NewDocumentKeepsDirtyExistingTabAndSaveAllSavesEachBufferAsync() =>
    await HeadlessTest.RunAsync(async () =>
    {
      var dialogs = CreateDialogs();
      using var first = new TestFile("first.zasm");
      using var second = new TestFile("second.zasm");

      dialogs.SetupSequence(d => d.SaveFileAsync(It.IsAny<string>()))
             .ReturnsAsync(first.File.Object).ReturnsAsync(second.File.Object);

      var shell = CreateShell(dialogs);
      shell.Editor.Text = "first buffer";
      var initial = shell.ActiveDocument!;

      await RunAsync(shell, shell.CmdNew);

      Assert.HasCount(2, shell.Documents);
      Assert.IsTrue(initial.Editor.IsModified);

      shell.Editor.Text = "second buffer";
      var active = shell.ActiveDocument;
      await RunAsync(shell, shell.CmdSaveAll);

      Assert.AreSame(active, shell.ActiveDocument);
      Assert.AreEqual("first buffer", first.WrittenText);
      Assert.AreEqual("second buffer", second.WrittenText);
      Assert.IsTrue(shell.Documents.All(document => !document.Editor.IsModified));

      dialogs.Verify(d => d.ConfirmSaveAsync(It.IsAny<string>()), Times.Never);
    });

  /// <summary>Checks that a folder replaces a manifest only after its edited tabs can close.</summary>
  /// <param name="fromSolution">Whether the active root is a solution instead of a standalone project.</param>
  /// <param name="recent">Whether to open the folder from history instead of Solution Explorer.</param>
  [TestMethod]
  [DataRow(false, false)]
  [DataRow(true, false)]
  [DataRow(false, true)]
  [DataRow(true, true)]
  public async Task OpeningFolderConfirmsWorkspaceChangesAsync(bool fromSolution, bool recent) =>
    await HeadlessTest.RunAsync(async () =>
    {
      var fixture = Directory.CreateTempSubdirectory("Zero.Ide.FolderSwitch-");
      try
      {
        var manifest = Path.Combine(fixture.FullName, fromSolution ? "App.zero" : "App.zproj");
        File.WriteAllText(manifest, fromSolution
          ? """<Solution><File Path="main.zasm" /></Solution>"""
          : """<Project><Entry Path="main.zasm" /></Project>""");

        var folder = Path.Combine(fixture.FullName, "next");
        var source = new TestFile(Path.Combine(fixture.FullName, "main.zasm"));
        var dialogs = CreateDialogs();

        dialogs.Setup(d => d.OpenFilesAsync()).ReturnsAsync([source.File.Object]);
        dialogs.Setup(d => d.OpenFolderAsync()).ReturnsAsync(folder);

        using var shell = CreateShell(dialogs);
        var explorer = shell.SolutionExplorer;
        var welcomeRequests = 0;
        shell.WelcomePageRequested += () => welcomeRequests++;

        Task OpenFolderAsync() => recent
          ? shell.CmdOpenRecentWorkspace.Execute(new RecentWorkspace(folder, true), null)
          : RunAsync(shell, explorer.CmdOpenFolder);

        await shell.OpenWorkspaceFileAsync(manifest);
        await RunAsync(shell, shell.CmdOpen);
        var root = explorer.Roots.Single();
        explorer.SelectedNode = root.Children.Single();
        var tab = shell.ActiveDocument!;
        tab.Editor.Text = "save before opening folder";

        await OpenFolderAsync();
        dialogs.Verify(d => d.ConfirmSaveAsync(It.IsAny<string>()), Times.Never);
        Assert.AreSame(root, explorer.Roots.Single());

        Directory.CreateDirectory(folder);
        dialogs.Setup(d => d.ConfirmSaveAsync("main.zasm")).ReturnsAsync(SaveChangesChoice.Cancel);
        await OpenFolderAsync();
        Assert.AreSame(root, explorer.Roots.Single());
        Assert.AreSame(tab, shell.ActiveDocument);
        Assert.IsTrue(tab.IsModified);

        dialogs.Setup(d => d.ConfirmSaveAsync("main.zasm")).ReturnsAsync(SaveChangesChoice.Save);
        source.SetReadOnly(true);
        await OpenFolderAsync();
        Assert.AreSame(root, explorer.Roots.Single());
        Assert.AreSame(tab, shell.ActiveDocument);
        Assert.AreEqual(manifest, shell.RecentWorkspaces.Items[0].Path);

        source.SetReadOnly(false);
        await OpenFolderAsync();
        Assert.AreEqual("save before opening folder", source.WrittenText);
        Assert.DoesNotContain(tab, shell.Documents);
        Assert.AreEqual(folder, explorer.Roots.Single().Path);
        Assert.AreEqual(new RecentWorkspace(folder, true), shell.RecentWorkspaces.Items[0]);
        Assert.AreEqual(0, welcomeRequests);
      }
      finally
      {
        fixture.Delete(true);
      }
    });

  [TestMethod]
  public async Task OpeningMultipleFilesCreatesIndependentTabsAndDeduplicatesPathsAsync() =>
    await HeadlessTest.RunAsync(async () =>
    {
      using var first = new TestFile("first.zasm", "mov eax, 1");
      using var second = new TestFile("second.ZSRC", "source text");
      var dialogs = CreateDialogs();

      dialogs.Setup(d => d.OpenFilesAsync())
             .ReturnsAsync([first.File.Object, second.File.Object]);

      var shell = CreateShell(dialogs);
      await RunAsync(shell, shell.CmdOpen);

      Assert.HasCount(3, shell.Documents);

      var firstTab = shell.Documents.Single(document => document.File == first.File.Object);
      var secondTab = shell.Documents.Single(document => document.File == second.File.Object);

      Assert.AreNotSame(firstTab.Editor.Document, secondTab.Editor.Document);
      Assert.AreSame(secondTab, shell.ActiveDocument);

      shell.DockFactory.Activate(firstTab);
      firstTab.Editor.Document.Insert(0, "changed ");

      Assert.AreEqual("first.zasm*", firstTab.DisplayTitle);
      Assert.AreEqual("first.zasm", firstTab.Title); // Dock adds its own visual '*' for IsModified.
      Assert.IsTrue(firstTab.IsModified);
      Assert.AreEqual("second.ZSRC", secondTab.Title);

      shell.DockFactory.Activate(secondTab);
      Assert.AreEqual("source text", shell.Editor.Text);

      await RunAsync(shell, shell.CmdOpen);
      Assert.HasCount(3, shell.Documents);
      Assert.AreSame(secondTab, shell.ActiveDocument);

      firstTab.Editor.Document.UndoStack.Undo();
      Assert.AreEqual("first.zasm", firstTab.Title);
      Assert.AreEqual("mov eax, 1", firstTab.Editor.Text);
    });

  /// <summary>Protects edits made while a project save is refreshing the XML editor.</summary>
  /// <param name="save">Whether the newer edit is saved before the read completes.</param>
  /// <returns>A task that completes after the delayed disk read finishes.</returns>
  [TestMethod]
  [DataRow(false)]
  [DataRow(true)]
  public async Task ReloadSkipsEditsMadeWhileReadingAsync(bool save)
  {
    using var folder = new TemporaryDirectory();
    var file = LocalTestFile.Create(Path.Combine(folder.Path, "Demo.zproj"));
    var pending = new TaskCompletionSource<Stream>();

    file.Setup(f => f.OpenReadAsync()).Returns(pending.Task);

    using var document = new EditorDocument(new EditorViewModel()) { File = file.Object };
    document.Editor.Load("<Project/>", "Demo.zproj");

    var reload = document.ReloadIfCleanAsync();
    document.Editor.Text = "<Project><!--draft--></Project>";
    byte[]? newerHash = null;

    if (save)
    {
      newerHash = [1, 2, 3];
      document.SavedContentsHash = newerHash;
      document.Editor.MarkSaved("Demo.zproj", document.Editor.Text);
    }

    pending.SetResult(new MemoryStream("<Project><!--saved--></Project>"u8.ToArray()));
    await reload;

    Assert.AreEqual("<Project><!--draft--></Project>", document.Editor.Text);
    Assert.AreEqual(!save, document.IsModified);
    Assert.AreSame(newerHash, document.SavedContentsHash);
  }

  [TestMethod]
  public async Task SaveAllCancellationKeepsRemainingDocumentsDirtyAsync() =>
    await HeadlessTest.RunAsync(async () =>
    {
      var dialogs = CreateDialogs();
      using var file = new TestFile("first.zasm");

      dialogs.SetupSequence(d => d.SaveFileAsync(It.IsAny<string>()))
             .ReturnsAsync(file.File.Object)
             .ReturnsAsync((IStorageFile?)null);

      var shell = CreateShell(dialogs);

      shell.Editor.Text = "first";
      await RunAsync(shell, shell.CmdNew);

      shell.Editor.Text = "second";
      await RunAsync(shell, shell.CmdNew);

      shell.Editor.Text = "third";
      var documents = shell.Documents.ToArray();
      await RunAsync(shell, shell.CmdSaveAll);

      Assert.IsFalse(documents[0].Editor.IsModified);
      Assert.IsTrue(documents[1].Editor.IsModified);
      Assert.IsTrue(documents[2].Editor.IsModified);
      Assert.AreSame(documents[2], shell.ActiveDocument);

      dialogs.Verify(d => d.SaveFileAsync(It.IsAny<string>()), Times.Exactly(2));
    });

  [TestMethod]
  public async Task SaveAllSkipsUnchangedTabsIncludingInitialPlaceholderAsync()
  {
    var dialogs = CreateDialogs();
    var shell = CreateShell(dialogs);
    await RunAsync(shell, shell.CmdSaveAll);
    dialogs.Verify(d => d.SaveFileAsync(It.IsAny<string>()), Times.Never);
  }

  [TestMethod]
  public async Task SaveAsCannotOverwriteAnotherOpenTabAsync() =>
    await HeadlessTest.RunAsync(async () =>
    {
      using var file = new TestFile("first.zasm", "first on disk");
      var dialogs = CreateDialogs();

      dialogs.Setup(d => d.OpenFilesAsync())
             .ReturnsAsync([file.File.Object]);

      dialogs.Setup(d => d.SaveFileAsync(It.IsAny<string>()))
             .ReturnsAsync(file.File.Object);

      var shell = CreateShell(dialogs);
      await RunAsync(shell, shell.CmdOpen);
      await RunAsync(shell, shell.CmdNew);

      shell.Editor.Text = "different content";
      await RunAsync(shell, shell.CmdSaveAs);

      Assert.AreEqual("first on disk", file.WrittenText);
      Assert.IsTrue(shell.Editor.IsModified);
      dialogs.Verify(d => d.ShowMessageAsync("Operation failed", It.Is<string>(message => message.Contains("already open"))), Times.Once);
    });

  [TestMethod]
  public async Task SaveWritesOnlyActiveDocumentAsync() =>
    await HeadlessTest.RunAsync(async () =>
    {
      using var first = new TestFile("first.zasm", "original first");
      using var second = new TestFile("second.zasm", "original second");
      var dialogs = CreateDialogs();

      dialogs.Setup(d => d.OpenFilesAsync())
             .ReturnsAsync([first.File.Object, second.File.Object]);

      var shell = CreateShell(dialogs);

      await RunAsync(shell, shell.CmdOpen);

      var firstTab = shell.Documents.Single(document => document.File == first.File.Object);
      var secondTab = shell.Documents.Single(document => document.File == second.File.Object);

      firstTab.Editor.Text = "edited first";
      secondTab.Editor.Text = "edited second";
      shell.DockFactory.Activate(firstTab);
      await RunAsync(shell, shell.CmdSave);

      Assert.AreEqual("edited first", first.WrittenText);
      Assert.AreEqual("original second", second.WrittenText);
      Assert.IsFalse(firstTab.Editor.IsModified);
      Assert.IsTrue(secondTab.Editor.IsModified);
    });

  /// <summary>Checks that workspace switches honor save decisions without requesting Welcome.</summary>
  /// <param name="fromSolution">Whether to switch from a solution to a project or the reverse.</param>
  [TestMethod]
  [DataRow(true)]
  [DataRow(false)]
  public async Task SwitchingWorkspaceConfirmsChangesWithoutWelcomeAsync(bool fromSolution) =>
    await HeadlessTest.RunAsync(async () =>
    {
      var fixture = Directory.CreateTempSubdirectory("Zero.Ide.Switch-");
      try
      {
        var project = Path.Combine(fixture.FullName, "App.zproj");
        var solution = Path.Combine(fixture.FullName, "Tools.zero");
        File.WriteAllText(project, """<Project><Entry Path="main.zasm" /></Project>""");
        File.WriteAllText(solution, """<Solution><File Path="notes.txt" /></Solution>""");

        var current = fromSolution ? solution : project;
        var destination = fromSolution ? project : solution;
        var source = new TestFile(Path.Combine(fixture.FullName, fromSolution ? "notes.txt" : "main.zasm"));

        var dialogs = CreateDialogs();
        dialogs.Setup(d => d.OpenFilesAsync()).ReturnsAsync([source.File.Object]);

        using var shell = CreateShell(dialogs);

        var welcomeRequests = 0;
        shell.WelcomePageRequested += () => welcomeRequests++;
        Assert.IsNull(shell.SolutionExplorer.Owner);

        await shell.OpenWorkspaceFileAsync(current);
        Assert.ContainsSingle(item => item == shell.SolutionExplorer, Descendants(shell.Layout));

        await RunAsync(shell, shell.CmdOpen);

        var tab = shell.ActiveDocument!;
        tab.Editor.Text = "save before switching";

        await shell.OpenWorkspaceFileAsync(current);
        await shell.OpenWorkspaceFileAsync(Path.Combine(fixture.FullName, "missing.zero"));

        dialogs.Verify(d => d.ConfirmSaveAsync(It.IsAny<string>()), Times.Never);
        var root = shell.SolutionExplorer.Roots.Single();

        Assert.AreEqual(current, root.Path);

        shell.SolutionExplorer.SelectedNode = root.Children.Single();

        var next = LocalTestFile.Create(destination);
        using var later = new TestFile("later.txt");
        dialogs.Setup(d => d.OpenFilesAsync()).ReturnsAsync([next.Object, later.File.Object]);
        dialogs.Setup(d => d.ConfirmSaveAsync(source.File.Object.Name)).ReturnsAsync(SaveChangesChoice.Cancel);
        await RunAsync(shell, shell.CmdOpen);

        Assert.AreSame(root, shell.SolutionExplorer.Roots.Single());
        Assert.AreSame(tab, shell.ActiveDocument);
        Assert.IsTrue(tab.IsModified);
        Assert.HasCount(2, shell.Documents);

        dialogs.Setup(d => d.ConfirmSaveAsync(source.File.Object.Name)).ReturnsAsync(SaveChangesChoice.Save);
        source.SetReadOnly(true);
        await shell.OpenWorkspaceFileAsync(destination);
        Assert.AreSame(root, shell.SolutionExplorer.Roots.Single());
        Assert.AreSame(tab, shell.ActiveDocument);

        source.SetReadOnly(false);
        await shell.OpenWorkspaceFileAsync(destination);
        Assert.AreEqual("save before switching", source.WrittenText);
        Assert.AreEqual(destination, shell.SolutionExplorer.Roots.Single().Path);
        Assert.DoesNotContain(tab, shell.Documents);
        Assert.AreEqual(0, welcomeRequests);
      }
      finally
      {
        fixture.Delete(true);
      }
    });

  [TestMethod]
  public async Task WorkspaceEnumeratesFoldersLazilyAndHandlesMissingDirectoriesAsync()
  {
    var root = Path.Combine(Path.GetTempPath(), "Zero.Ide.Workspace.Tests", Guid.NewGuid().ToString("N"));
    Directory.CreateDirectory(Path.Combine(root, "nested"));

    File.WriteAllText(Path.Combine(root, "main.ZASM"), "ret");
    File.WriteAllText(Path.Combine(root, "next.zsrc"), "source");
    File.WriteAllText(Path.Combine(root, "nested", "child.zasm"), "ret");

    try
    {
      var node = new WorkspaceNode(root, true);
      Assert.IsTrue(node.Children.Single().IsPlaceholder);

      await node.LoadChildrenAsync();
      Assert.HasCount(3, node.Children);
      Assert.IsTrue(node.Children[0].IsDirectory);

      var nested = node.Children.Single(child => child.Name == "nested");
      Assert.IsTrue(nested.Children.Single().IsPlaceholder);

      await nested.LoadChildrenAsync();
      Assert.AreEqual("child.zasm", nested.Children.Single().Name);

      var missing = new WorkspaceNode(Path.Combine(root, "missing"), true);
      await missing.LoadChildrenAsync();
      Assert.IsEmpty(missing.Children);
      Assert.IsFalse(string.IsNullOrEmpty(missing.ErrorMessage));
    }
    finally
    {
      var fixtureRoot = Path.GetFullPath(Path.Combine(Path.GetTempPath(), "Zero.Ide.Workspace.Tests")) + Path.DirectorySeparatorChar;
      Assert.IsTrue(Path.GetFullPath(root).StartsWith(fixtureRoot, StringComparison.OrdinalIgnoreCase));
      Directory.Delete(root, true);
    }
  }

  private static Mock<IEditorDialogService> CreateDialogs()
  {
    var dialogs = new Mock<IEditorDialogService>();
    dialogs.Setup(d => d.ShowNewFileAsync(It.IsAny<string?>(), It.IsAny<string?>(), It.IsAny<string>()))
           .ReturnsAsync((string? project, string? solution, string name) => new NewFileResult(name + ".zasm", ""));

    dialogs.Setup(d => d.ShowMessageAsync(It.IsAny<string>(), It.IsAny<string>())).Returns(Task.CompletedTask);
    return dialogs;
  }

  private static MainWindowViewModel CreateShell(Mock<IEditorDialogService> dialogs) => new(new EditorViewModel(), dialogs.Object);

  private static IEnumerable<IDockable> Descendants(IDockable dockable)
  {
    yield return dockable;

    if (dockable is not IDock dock || dock.VisibleDockables is null)
      yield break;

    foreach (var child in dock.VisibleDockables)
      foreach (var descendant in Descendants(child))
        yield return descendant;
  }

  private static async Task RunAsync(MainWindowViewModel shell, DelegateCommand command)
  {
    Assert.IsTrue(command.CanExecute());
    var complete = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

    PropertyChangedEventHandler changed = (_, e) =>
    {
      if (e.PropertyName == nameof(shell.IsBusy) && !shell.IsBusy)
        complete.TrySetResult();
    };

    shell.PropertyChanged += changed;
    try
    {
      command.Execute();
      await complete.Task.WaitAsync(TimeSpan.FromSeconds(5));
    }
    finally
    {
      shell.PropertyChanged -= changed;
    }
  }

  private sealed class TestFile : IDisposable
  {
    private readonly TemporaryDirectory? _directory;
    private readonly string _path;

    public TestFile(string path, string text = "")
    {
      if (!Path.IsPathFullyQualified(path))
      {
        _directory = new TemporaryDirectory();
        path = Path.Combine(_directory.Path, path);
      }

      _path = path;
      Directory.CreateDirectory(Path.GetDirectoryName(path)!);
      System.IO.File.WriteAllText(path, text);
      File = LocalTestFile.Create(path);
    }

    public Mock<IStorageFile> File { get; }

    public string WrittenText => System.IO.File.ReadAllText(_path);

    public void Dispose() => _directory?.Dispose();

    public void SetReadOnly(bool readOnly) => new FileInfo(_path).IsReadOnly = readOnly;
  }
}
