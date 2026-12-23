// Copyright Xeno Innovations, Inc. 2026
// See the LICENSE file in the project root for more information.

using System;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Moq;
using Prism.Dialogs;
using Zero.Ide.Models;
using Zero.Ide.Services;
using Zero.Ide.ViewModels;
using Zero.Ide.Views;

namespace Zero.Ide.Tests;

/// <summary>Verifies workspace file actions, rename safety, and context-menu selection and bindings.</summary>
[TestClass]
[DoNotParallelize]
public class WorkspaceActionTests
{
  public TestContext TestContext { get; set; }

  /// <summary>Verifies right-click selection, context-menu bindings and icons, and disabled actions for directory selections.</summary>
  [TestMethod]
  public async Task ContextMenuTargetsRightClickedFileAsync()
  {
    await HeadlessTest.RunAsync(() =>
    {
      var opened = string.Empty;
      var renamed = string.Empty;
      var revealed = string.Empty;

      var model = new SolutionExplorerViewModel(new Prism.Commands.DelegateCommand(() => { }),
        path => { opened = path; return Task.CompletedTask; },
        (node, _) => { renamed = node.Path; return Task.CompletedTask; },
        path => { revealed = path; return Task.CompletedTask; },
        setStartupProject: project => { project.IsStartupProject = true; return Task.CompletedTask; },
        setStartupFile: file => { file.IsProjectEntry = true; return Task.CompletedTask; },
        addExistingFiles: new Prism.Commands.DelegateCommand(() => { }),
        removeFromProject: new Prism.Commands.DelegateCommand(() => { }),
        deleteFile: new Prism.Commands.DelegateCommand(() => { }));

      var first = new WorkspaceNode("first.zasm", false);
      var second = new WorkspaceNode("second.zasm", false);

      model.Roots.Add(first);
      model.Roots.Add(second);

      var view = new SolutionExplorerView { DataContext = model };
      var window = new Window { Content = view, Width = 500, Height = 400 };

      try
      {
        window.Show();
        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();
        var tree = view.FindControl<TreeView>("WorkspaceTree")!;

        tree.SelectedItem = first;
        var secondContainer = tree.ContainerFromItem(second)!;
        var point = secondContainer.TranslatePoint(new Point(30, secondContainer.Bounds.Height / 2), window)!.Value;

        window.MouseDown(point, MouseButton.Right);
        window.MouseUp(point, MouseButton.Right);
        Dispatcher.UIThread.RunJobs();

        Assert.AreSame(second, tree.SelectedItem);
        Assert.AreSame(second, model.SelectedNode);

        var menu = tree.ContextMenu!;

        if (!menu.IsOpen)
          menu.Open(tree);

        Dispatcher.UIThread.RunJobs();
        var items = menu.Items.OfType<MenuItem>().Where(item => item.IsVisible).ToArray();

        Assert.AreSequenceEqual(new[] { "Open", "Rename", "Code Cleanup", "Open in File Explorer" }, items.Select(item => (string)item.Header!).ToArray());

        Assert.IsFalse(items[2].IsEnabled);

        foreach (var item in items)
          Assert.IsInstanceOfType<PathIcon>(item.Icon);

        foreach (var index in new[] { 0, 1, 3 })
        {
          Assert.AreSame(second, items[index].CommandParameter);
          Assert.IsTrue(items[index].Command!.CanExecute(second));
          items[index].Command!.Execute(second);
          if (index == 1)
          {
            Assert.IsTrue(second.IsRenaming);
            second.RenameText = "renamed.zasm";
            model.CmdCommitRename.Execute(second);
          }
        }

        Assert.AreEqual(second.Path, opened);
        Assert.AreEqual(second.Path, renamed);
        Assert.AreEqual(second.Path, revealed);
        menu.Close();

        var folder = new WorkspaceNode("folder", true, false);

        Assert.IsFalse(model.CmdOpenItem.CanExecute(folder));
        Assert.IsFalse(model.CmdRenameItem.CanExecute(folder));
        Assert.IsFalse(model.CmdRevealItem.CanExecute(folder));

        var solutionPath = Path.Combine(Path.GetTempPath(), "Sample.zero");
        var project = WorkspaceNode.CreateGroup("Sample.zproj", "Sample.zproj", []);

        project.IsProject = true;

        var solution = WorkspaceNode.CreateGroup(solutionPath, "Sample.zero", [project]);
        solution.IsSolution = true;
        model.LoadManifest(solutionPath, solution);
        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();

        var projectItem = tree.GetVisualDescendants().OfType<TreeViewItem>()
          .Single(item => ReferenceEquals(item.DataContext, project));

        var projectPoint = projectItem.TranslatePoint(new Point(30, projectItem.Bounds.Height / 2), window)!.Value;

        window.MouseDown(projectPoint, MouseButton.Right);
        window.MouseUp(projectPoint, MouseButton.Right);

        if (!menu.IsOpen)
          menu.Open(tree);

        Dispatcher.UIThread.RunJobs();
        var startupItem = menu.Items.OfType<MenuItem>().Single(item => Equals(item.Header, "Set as Startup Project"));

        var addExisting = menu.Items.OfType<MenuItem>().Single(item => Equals(item.Header, "Add Existing File..."));
        Assert.IsTrue(addExisting.IsVisible);
        Assert.AreSame(model.CmdAddExistingFiles, addExisting.Command);
        Assert.IsTrue(startupItem.IsVisible);
        Assert.AreSame(project, startupItem.CommandParameter);
        Assert.IsTrue(startupItem.Command!.CanExecute(project));

        startupItem.Command.Execute(project);
        Dispatcher.UIThread.RunJobs();
        var label = projectItem.GetVisualDescendants().OfType<TextBlock>().Single(text => text.Name == "FileNameText");
        Assert.AreEqual(FontWeight.Bold, label.FontWeight);
        menu.Close();

        var installer = WorkspaceNode.CreateGroup("Setup.nsisproj", "Setup.nsisproj", []);
        installer.IsProject = true;
        var script = new WorkspaceNode("Tools.nsi", false) { ProjectOwner = installer, CanBeStartupFile = true };
        installer.Children.Add(script);
        model.LoadManifest(installer.Path, installer);

        Dispatcher.UIThread.RunJobs();

        window.UpdateLayout();
        var scriptItem = tree
          .GetVisualDescendants()
          .OfType<TreeViewItem>()
          .Single(item => ReferenceEquals(item.DataContext, script));

        var scriptPoint = scriptItem.TranslatePoint(new Point(30, scriptItem.Bounds.Height / 2), window)!.Value;
        window.MouseDown(scriptPoint, MouseButton.Right);
        window.MouseUp(scriptPoint, MouseButton.Right);

        if (!menu.IsOpen)
          menu.Open(tree);

        Dispatcher.UIThread.RunJobs();

        var startupFile = menu.Items.OfType<MenuItem>().Single(item => Equals(item.Header, "Set as Startup File"));
        var remove = menu.Items.OfType<MenuItem>().Single(item => Equals(item.Header, "Remove from Project"));

        var delete = menu.Items.OfType<MenuItem>().Single(item => Equals(item.Header, "Delete"));
        Assert.IsTrue(delete.IsVisible);
        Assert.IsTrue(delete.IsEnabled);
        Assert.AreSame(model.CmdDeleteFile, delete.Command);
        Assert.IsTrue(remove.IsVisible);
        Assert.IsTrue(remove.IsEnabled);
        Assert.AreSame(model.CmdRemoveFromProject, remove.Command);
        Assert.IsTrue(startupFile.IsVisible);
        Assert.AreSame(script, startupFile.CommandParameter);

        startupFile.Command!.Execute(script);
        Dispatcher.UIThread.RunJobs();
        var scriptLabel = scriptItem.GetVisualDescendants().OfType<TextBlock>().Single(text => text.Name == "FileNameText");

        Assert.AreEqual(FontWeight.Bold, scriptLabel.FontWeight);
        Assert.IsFalse(remove.IsEnabled);
        Assert.IsFalse(delete.IsEnabled);
      }
      finally
      {
        window.Close();
      }
    });
  }

  /// <summary>Verifies canceled deletion, rename rollback and confirmed removal of nested declarations.</summary>
  [TestMethod]
  public async Task DeleteProjectFolderAsync() => await HeadlessTest.RunAsync(async () =>
      {
        var root = Directory.CreateTempSubdirectory();
        using var files = new WorkspaceFixture();
        using var shell = new MainWindowViewModel(new EditorViewModel(), files.Dialogs.Object);
        var explorer = shell.SolutionExplorer;
        try
        {
          var manifest = Path.Combine(root.FullName, "App.zproj");
          var source = root.CreateSubdirectory("lib");
          var nested = source.CreateSubdirectory("nested");
          var file = Path.Combine(nested.FullName, "lib.zasm");
          File.WriteAllText(file, "original");
          File.WriteAllText(manifest, """
          <Project>
            <Entry Path="main.zasm"/>
            <File Path="lib/nested/lib.zasm"/>
            <Folder Path="lib"/>
            <Folder Path="lib/nested"/>
            <IncludeDirectory Path="lib/nested"/>
          </Project>
          """);
          await shell.OpenWorkspaceFileAsync(manifest);
          await shell.OpenWorkspaceFileAsync(file);
          var document = shell.ActiveDocument!;
          document.Editor.Text = "edited";
          var project = explorer.Roots.Single();
          var folder = project.Children.Single(n => n.Name == "lib");
          var saved = File.ReadAllText(manifest);
          File.WriteAllText(manifest, "<broken>");
          await shell.RenameWorkspaceFileAsync(folder, "renamed");
          Assert.IsTrue(File.Exists(file));
          Assert.AreEqual(file, document.File!.TryGetLocalPath());
          File.WriteAllText(manifest, saved);

          explorer.SelectedNode = folder;
          Assert.IsTrue(explorer.CanDeleteItem);
          files.Dialogs.SetupSequence(d => d.ConfirmDeleteFolderAsync(source.FullName, true))
            .ReturnsAsync(false).ReturnsAsync(true);
          explorer.CmdDeleteFile!.Execute();
          Assert.IsTrue(File.Exists(file));
          Assert.AreEqual(saved, File.ReadAllText(manifest));
          Assert.Contains(document, shell.Documents);
          explorer.CmdDeleteFile.Execute();
          for (var i = 0; shell.IsBusy && i < 500; i++)
            await Task.Delay(10);

          Assert.IsFalse(Directory.Exists(source.FullName));
          Assert.DoesNotContain(document, shell.Documents);
          Assert.AreEqual("main.zasm", project.Children.Single().Name);
          Assert.DoesNotContain("lib", File.ReadAllText(manifest));
          Assert.IsEmpty(shell.Workspaces.Load(manifest).StartupProject!.Files);
        }
        finally
        {
          root.Delete(true);
        }
      });

  /// <summary>Routes a multi-file drop to the hovered project and verifies nested physical folder imports.</summary>
  [TestMethod]
  public async Task DropFilesIntoProjectAndFolderAsync() => await HeadlessTest.RunAsync(async () =>
    {
      var fixture = Directory.CreateTempSubdirectory("zero-project-drop-");
      using var files = new WorkspaceFixture();
      using var shell = new MainWindowViewModel(new EditorViewModel(), files.Dialogs.Object);
      var explorer = shell.SolutionExplorer;
      var view = new SolutionExplorerView { DataContext = explorer };
      var window = new Window { Content = view, Width = 500, Height = 600 };
      try
      {
        var project = Path.Combine(fixture.FullName, "App.zproj");
        var solution = Path.Combine(fixture.FullName, "App.zero");
        var include = fixture.CreateSubdirectory("include");
        var nested = include.CreateSubdirectory("nested");
        File.WriteAllText(project, """<Project><Entry Path="main.zasm"/><IncludeDirectory Path="include"/></Project>""");
        File.WriteAllText(solution, """<Solution><Folder Name="Apps"><Project Path="App.zproj"/></Folder></Solution>""");
        File.WriteAllText(files.Renamed, "second");
        window.Show();
        var tree = view.FindControl<TreeView>("WorkspaceTree")!;
        Assert.IsFalse(DragDrop.GetAllowDrop(tree));
        await shell.OpenWorkspaceFileAsync(solution);
        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();
        var root = explorer.Roots.Single();
        var group = root.Children.Single();
        var app = group.Children.Single();
        var folder = app.Children.Single(c => c.CanExpand);
        Assert.IsTrue(DragDrop.GetAllowDrop(tree));
        Assert.IsFalse(explorer.CanDropFiles(root));
        Assert.IsFalse(explorer.CanDropFiles(group));
        Assert.IsFalse(explorer.CanDropFiles(app.Children[0]));
        Assert.IsTrue(explorer.CanDropFiles(app));
        Assert.AreSame(root, explorer.SelectedNode);

        var row = tree.GetVisualDescendants().OfType<TreeViewItem>().Single(i => i.DataContext == app);
        var transfer = new DataTransfer();
        foreach (var path in new[] { files.Original, files.Renamed })
          transfer.Add(DataTransferItem.CreateFile((await files.Dialogs.Object.GetLocalFileAsync(path))!));

        var over = new DragEventArgs(DragDrop.DragOverEvent, transfer, row, default, KeyModifiers.None)
        { DragEffects = DragDropEffects.Copy };
        row.RaiseEvent(over);
        Assert.AreEqual(DragDropEffects.Copy, over.DragEffects);
        Assert.IsTrue(row.Classes.Contains("file-drop-target"));
        var drop = new DragEventArgs(DragDrop.DropEvent, transfer, row, default, KeyModifiers.None)
        { DragEffects = DragDropEffects.Copy };
        row.RaiseEvent(drop);
        Assert.IsTrue(drop.Handled);
        Assert.IsFalse(row.Classes.Contains("file-drop-target"));
        for (var i = 0; shell.IsBusy && i < 500; i++)
          await Task.Delay(10);

        Assert.AreEqual("original", File.ReadAllText(Path.Combine(fixture.FullName, "original.zasm")));
        Assert.AreEqual("second", File.ReadAllText(Path.Combine(fixture.FullName, "renamed.zasm")));
        Assert.IsTrue(File.Exists(files.Original));

        await folder.LoadChildrenAsync();
        var target = folder.Children.Single();
        await explorer.DropFilesAsync(target, [files.Original, files.Renamed]);

        Assert.IsTrue(target.IsExpanded);
        Assert.HasCount(2, target.Children);

        var loaded = shell.Workspaces.Load(solution).StartupProject!;

        Assert.AreEqual(Path.Combine(fixture.FullName, "main.zasm"), loaded.EntryPath);
        Assert.HasCount(4, loaded.Files);
        Assert.Contains(Path.Combine(nested.FullName, "original.zasm"), loaded.Files);

        explorer.LoadFolder(fixture.FullName);

        Assert.IsFalse(explorer.CanDropFiles(explorer.Roots.Single()));
        Assert.IsFalse(explorer.CanDropFiles(app));
        files.Dialogs.Verify(d => d.ShowMessageAsync(It.IsAny<string>(), It.IsAny<string>()), Times.Never);
      }
      finally
      {
        window.Close();
        fixture.Delete(true);
      }
    });

  /// <summary>Checks folder-only workspaces, including root protection and already expanded children.</summary>
  [TestMethod]
  public async Task EditLooseWorkspaceFolderAsync() => await HeadlessTest.RunAsync(async () =>
      {
        var root = Directory.CreateTempSubdirectory();
        using var files = new WorkspaceFixture();
        using var shell = new MainWindowViewModel(new EditorViewModel(), files.Dialogs.Object);
        var explorer = shell.SolutionExplorer;
        try
        {
          var source = root.CreateSubdirectory("before");
          File.WriteAllText(Path.Combine(source.FullName, "main.zasm"), "original");
          explorer.LoadFolder(root.FullName);
          var parent = explorer.Roots.Single();
          await parent.LoadChildrenAsync();
          Assert.IsFalse(explorer.CmdRenameItem.CanExecute(parent));
          var folder = parent.Children.Single();
          await folder.LoadChildrenAsync();
          var child = folder.Children.Single();
          explorer.CmdRenameItem.Execute(folder);
          folder.RenameText = "after";
          await explorer.CmdCommitRename.Execute(folder, null);
          Assert.AreEqual(Path.Combine(root.FullName, "after", "main.zasm"), child.Path);
          Assert.IsTrue(File.Exists(child.Path));
          files.Dialogs.Setup(d => d.ConfirmDeleteFolderAsync(folder.Path, false)).ReturnsAsync(true);
          explorer.CmdDeleteFile!.Execute();
          for (var i = 0; shell.IsBusy && i < 500; i++)
            await Task.Delay(10);

          Assert.IsEmpty(parent.Children);
          Assert.IsFalse(File.Exists(child.Path));
          Assert.IsTrue(Directory.Exists(root.FullName));
        }
        finally
        {
          root.Delete(true);
        }
      });

  /// <summary>Verifies double-click opens files and a slower second click edits the name inline with confirmation and cancellation.</summary>
  /// <param name="action">The gesture or inline editing completion action to exercise.</param>
  [TestMethod]
  [DataRow("double-click")]
  [DataRow("Enter")]
  [DataRow("Escape")]
  [DataRow("LostFocus")]
  public async Task FilenameClicksDistinguishOpenAndInlineRenameAsync(string action)
  {
    await HeadlessTest.RunAsync(async () =>
    {
      var opened = 0;
      string? renamed = null;
      var model = new SolutionExplorerViewModel(new Prism.Commands.DelegateCommand(() => { }),
        _ => { opened++; return Task.CompletedTask; },
        (_, name) => { renamed = name; return Task.CompletedTask; });

      var node = new WorkspaceNode("first.zasm", false);
      model.Roots.Add(node);

      var view = new SolutionExplorerView { DataContext = model };
      var window = new Window { Content = view, Width = 500, Height = 400 };

      try
      {
        window.Show();
        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();

        var tree = view.FindControl<TreeView>("WorkspaceTree")!;
        var label = tree.GetVisualDescendants().OfType<TextBlock>().Single(text => text.Name == "FileNameText");

        Assert.AreEqual(tree.FontSize, label.FontSize);

        var point = label.TranslatePoint(new Point(label.Bounds.Width / 2, label.Bounds.Height / 2), window)!.Value;
        window.MouseDown(point, MouseButton.Left);
        window.MouseUp(point, MouseButton.Left);
        Assert.AreSame(node, model.SelectedNode);
        Assert.IsFalse(node.IsRenaming);

        if (action != "double-click")
          await Task.Delay(window.PlatformSettings!.GetDoubleTapTime(PointerType.Mouse) + TimeSpan.FromMilliseconds(75));

        window.MouseDown(point, MouseButton.Left);
        window.MouseUp(point, MouseButton.Left);
        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();

        if (action == "double-click")
        {
          Assert.AreEqual(1, opened);
          Assert.IsFalse(node.IsRenaming);
          Assert.IsNull(renamed);
          return;
        }

        Assert.AreEqual(0, opened);
        Assert.IsTrue(node.IsRenaming);
        var editor = tree.GetVisualDescendants().OfType<TextBox>().Single(text => text.Name == "RenameEditor");

        Assert.IsTrue(editor.IsEffectivelyVisible);
        Assert.IsTrue(editor.IsFocused);
        Assert.AreEqual("first", editor.SelectedText);
        Assert.AreEqual(tree.FontSize, editor.FontSize);

        window.KeyTextInput("renamed"); // Replace only the selected basename, preserving the extension.
        Assert.AreEqual("renamed.zasm", node.RenameText);

        if (action == "LostFocus")
          Assert.IsTrue(view.GetVisualDescendants().OfType<Button>().First().Focus());
        else
        {
          var key = action == "Enter" ? PhysicalKey.Enter : PhysicalKey.Escape;
          window.KeyPressQwerty(key, RawInputModifiers.None);
          window.KeyReleaseQwerty(key, RawInputModifiers.None);
        }

        Dispatcher.UIThread.RunJobs();

        Assert.IsFalse(node.IsRenaming);
        Assert.AreEqual(action == "Escape" ? null : "renamed.zasm", renamed);
        Assert.AreEqual("first.zasm", node.Name, "The filename changes only after the shell completes the filesystem operation.");
        Assert.AreEqual(0, opened);
      }
      finally
      {
        window.Close();
      }
    });
  }

  /// <summary>Verifies text startup and duplicate file references move together without changing other XML.</summary>
  [TestMethod]
  public async Task MoveNsisStartupFileAsync() => await HeadlessTest.RunAsync(async () =>
    {
      var root = Directory.CreateTempSubdirectory();
      using var files = new WorkspaceFixture();
      using var shell = new MainWindowViewModel(new EditorViewModel(), files.Dialogs.Object);
      try
      {
        var manifest = Path.Combine(root.FullName, "Installer.nsisproj");
        var source = Path.Combine(root.FullName, "setup.nsi");

        File.WriteAllText(source, "script");
        File.WriteAllText(manifest, """
      <Project>
        <Startup>setup.nsi</Startup>
        <File Path="setup.nsi" />
        <Folder Path="tools" />
      </Project>
      """);

        root.CreateSubdirectory("tools");
        await shell.OpenWorkspaceFileAsync(manifest);

        var explorer = shell.SolutionExplorer;
        var project = explorer.Roots.Single();
        var folder = project.Children.Single(n => n.CanExpand);
        var entry = project.Children.Single(n => n.IsStartupFile);

        await explorer.MoveItemAsync(entry, folder);
        var xml = System.Xml.Linq.XElement.Load(manifest);

        Assert.AreEqual("tools/setup.nsi", xml.Element("Startup")!.Value);
        Assert.AreEqual("tools/setup.nsi", xml.Element("File")!.Attribute("Path")!.Value);
        Assert.AreSame(entry, folder.Children.Single());
        Assert.IsTrue(entry.IsStartupFile);
      }
      finally
      {
        root.Delete(true);
      }
    });

  /// <summary>Drags an open entry into a new folder and verifies nested moves, rollback and reopening.</summary>
  [TestMethod]
  public async Task MoveProjectFilesBetweenFoldersAsync() => await HeadlessTest.RunAsync(async () =>
    {
      var root = Directory.CreateTempSubdirectory();
      using var files = new WorkspaceFixture();
      using var shell = new MainWindowViewModel(new EditorViewModel(), files.Dialogs.Object);
      var explorer = shell.SolutionExplorer;
      var view = new SolutionExplorerView { DataContext = explorer };
      var window = new Window { Content = view, Width = 500, Height = 600 };

      try
      {
        var manifest = Path.Combine(root.FullName, "App.zproj");
        var original = Path.Combine(root.FullName, "main.zasm");
        File.WriteAllText(original, "original");
        File.WriteAllText(manifest, """<Project><Entry Path="main.zasm" Point="start"/><File Path="other.zasm"/></Project>""");
        File.WriteAllText(Path.Combine(root.FullName, "other.zasm"), "other");

        await shell.OpenWorkspaceFileAsync(manifest);
        await shell.OpenWorkspaceFileAsync(original);

        var editor = shell.ActiveDocument!;
        editor.Editor.Text = "unsaved";
        var project = explorer.Roots.Single();
        var entry = project.Children.Single(n => n.IsProjectEntry);
        var other = project.Children.Single(n => !n.IsProjectEntry);
        explorer.SelectedNode = project;
        window.Show();
        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();

        async Task EditFolderAsync(string name, PhysicalKey key)
        {
          explorer.CmdNewFolder!.Execute();
          await WaitAsync();
          window.UpdateLayout();
          Dispatcher.UIThread.RunJobs();
          var input = view.GetVisualDescendants().OfType<TextBox>()
            .Single(t => t.Name == "RenameEditor" && t.IsEffectivelyVisible);

          Assert.IsTrue(input.IsFocused);
          Assert.AreEqual("New Folder", input.SelectedText);

          window.KeyTextInput(name);
          window.KeyPressQwerty(key, RawInputModifiers.None);
          window.KeyReleaseQwerty(key, RawInputModifiers.None);
          await WaitAsync();
        }

        Assert.IsTrue(explorer.CanNewFolder);

        var before = File.ReadAllText(manifest);
        await EditFolderAsync("discard", PhysicalKey.Escape);
        Assert.AreEqual(before, File.ReadAllText(manifest));
        Assert.IsFalse(Directory.Exists(Path.Combine(root.FullName, "discard")));
        Assert.AreSame(project, explorer.SelectedNode);
        Assert.HasCount(2, project.Children);

        await EditFolderAsync("src", PhysicalKey.Enter);
        var folder = project.Children.Single(n => n.CanExpand);

        Assert.AreSame(folder, explorer.SelectedNode);
        Assert.IsTrue(explorer.CanNewFolder);

        await EditFolderAsync("nested", PhysicalKey.Enter);
        var nested = folder.Children.Single();
        Assert.IsTrue(Directory.Exists(nested.Path));
        Assert.IsFalse(explorer.CanMoveItem(entry, project));

        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();

        Point Center(WorkspaceNode node)
        {
          var text = view.GetVisualDescendants().OfType<TextBlock>()
            .Single(t => t.Name == "FileNameText" && t.DataContext == node);
          return text.TranslatePoint(new Point(5, text.Bounds.Height / 2), window)!.Value;
        }

        var from = Center(entry);
        var to = Center(folder);
        window.MouseDown(from, MouseButton.Left);
        Assert.IsTrue(explorer.CanMoveItem(entry, folder));

        window.MouseMove(to, RawInputModifiers.LeftMouseButton);
        Assert.Contains(row => row.DataContext == folder && row.Classes.Contains("file-drop-target"), view.GetVisualDescendants().OfType<TreeViewItem>());

        window.MouseUp(to, MouseButton.Left);
        await WaitAsync();

        var moved = Path.Combine(folder.Path, "main.zasm");

        Assert.AreEqual(moved, entry.Path);
        Assert.IsFalse(File.Exists(original));
        Assert.AreEqual("original", File.ReadAllText(moved));
        Assert.AreEqual(moved, editor.File!.TryGetLocalPath());
        Assert.AreEqual("unsaved", editor.Editor.Text);
        Assert.IsTrue(editor.Editor.IsModified);
        Assert.AreEqual(moved, shell.Workspaces.Load(manifest).StartupProject!.EntryPath);

        var destination = folder.Children.Single(n => n.CanExpand);
        await explorer.MoveItemAsync(other, destination);
        Assert.AreEqual(Path.Combine(destination.Path, "other.zasm"), shell.Workspaces.Load(manifest).StartupProject!.Files.Single());

        await explorer.MoveItemAsync(other, project);
        Assert.Contains(other, project.Children);

        var saved = File.ReadAllText(manifest);
        File.WriteAllText(original, "existing");
        await explorer.MoveItemAsync(entry, project);
        Assert.AreEqual("existing", File.ReadAllText(original));
        Assert.AreEqual(saved, File.ReadAllText(manifest));

        File.WriteAllText(manifest, "<broken>");
        await explorer.MoveItemAsync(other, folder);
        Assert.IsTrue(File.Exists(Path.Combine(root.FullName, "other.zasm")));
        Assert.IsFalse(File.Exists(Path.Combine(folder.Path, "other.zasm")));

        File.WriteAllText(manifest, saved);
        var reopened = shell.Workspaces.Load(manifest).Root.Children.Single(n => n.CanExpand);
        await reopened.LoadChildrenAsync();

        Assert.Contains(n => n.IsProjectEntry, reopened.Children);
        Assert.Contains(n => n.Name == "nested", reopened.Children);

        async Task WaitAsync()
        {
          for (var i = 0; shell.IsBusy && i < 500; i++)
            await Task.Delay(10, TestContext.CancellationToken);

          Assert.IsFalse(shell.IsBusy);
        }
      }
      finally
      {
        window.Close();
        root.Delete(true);
      }
    });

  /// <summary>Drags a directory with a dirty startup source, collapsed children and include paths.</summary>
  [TestMethod]
  public async Task MoveProjectFolderTreeAsync() => await HeadlessTest.RunAsync(async () =>
      {
        var root = Directory.CreateTempSubdirectory();
        using var files = new WorkspaceFixture();
        using var shell = new MainWindowViewModel(new EditorViewModel(), files.Dialogs.Object);
        var explorer = shell.SolutionExplorer;
        var view = new SolutionExplorerView { DataContext = explorer };
        var window = new Window { Content = view, Width = 500, Height = 600 };
        try
        {
          var manifest = Path.Combine(root.FullName, "App.zproj");
          var src = root.CreateSubdirectory("src");
          var nested = src.CreateSubdirectory("sub");
          nested.CreateSubdirectory("empty");
          var original = Path.Combine(nested.FullName, "main.zasm");
          File.WriteAllText(original, "original");
          File.WriteAllText(Path.Combine(nested.FullName, "lib.zasm"), "library");
          File.WriteAllText(Path.Combine(src.FullName, "notes.txt"), "unlisted");
          var output = root.CreateSubdirectory("dest");
          File.WriteAllText(manifest, """
          <Project>
            <Entry Path="src/sub/main.zasm" Point="start"/>
            <File Path="src/sub/lib.zasm"/>
            <Folder Path="src"/>
            <Folder Path="src/sub/empty"/>
            <Folder Path="dest"/>
            <IncludeDirectory Path="src/sub"/>
          </Project>
          """);
          await shell.OpenWorkspaceFileAsync(manifest);
          await shell.OpenWorkspaceFileAsync(original);
          var editor = shell.ActiveDocument!;
          editor.Editor.Text = "unsaved";
          var project = explorer.Roots.Single();
          var folder = project.Children.Single(n => n.Name == "src");
          var target = project.Children.Single(n => n.Name == "dest");
          await folder.LoadChildrenAsync();
          var sub = folder.Children.Single(n => n.IsDirectory);
          Assert.IsFalse(explorer.CanMoveItem(folder, sub));
          Assert.IsFalse(explorer.CanMoveItem(folder, folder));
          Assert.IsFalse(explorer.CanMoveItem(folder, project));
          window.Show();
          Dispatcher.UIThread.RunJobs();
          window.UpdateLayout();

          Point Center(WorkspaceNode node)
          {
            var label = view.GetVisualDescendants().OfType<TextBlock>()
              .Single(t => t.Name == "FileNameText" && t.DataContext == node);
            return label.TranslatePoint(new Point(5, label.Bounds.Height / 2), window)!.Value;
          }

          var to = Center(target);
          window.MouseDown(Center(folder), MouseButton.Left);
          window.MouseMove(to, RawInputModifiers.LeftMouseButton);
          Assert.Contains(row => row.DataContext == target && row.Classes.Contains("file-drop-target"),
            view.GetVisualDescendants().OfType<TreeViewItem>());
          window.MouseUp(to, MouseButton.Left);
          for (var i = 0; shell.IsBusy && i < 500; i++)
            await Task.Delay(10);

          var moved = Path.Combine(output.FullName, "src");
          var movedSub = Path.Combine(moved, "sub");
          Assert.IsFalse(Directory.Exists(src.FullName));
          Assert.IsTrue(File.Exists(Path.Combine(moved, "notes.txt")));
          Assert.AreSame(folder, target.Children.Single());
          Assert.AreSame(folder, explorer.SelectedNode);
          Assert.IsTrue(target.IsExpanded);
          Assert.AreEqual(movedSub, sub.Path);
          await sub.LoadChildrenAsync();
          Assert.AreSame(project, sub.Children.Single(n => n.IsProjectEntry).ProjectOwner);
          var loaded = shell.Workspaces.Load(manifest).StartupProject!;
          Assert.AreEqual(Path.Combine(movedSub, "main.zasm"), loaded.EntryPath);
          Assert.AreEqual(loaded.EntryPath, editor.File!.TryGetLocalPath());
          Assert.AreEqual("unsaved", editor.Editor.Text);
          Assert.IsTrue(editor.Editor.IsModified);
          Assert.AreEqual(Path.Combine(movedSub, "lib.zasm"), loaded.Files.Single());
          Assert.AreEqual(movedSub, loaded.Options.IncludeDirectories.Single());
          Assert.Contains("dest/src/sub/empty", File.ReadAllText(manifest));
          files.Dialogs.Verify(d => d.ShowMessageAsync(It.IsAny<string>(), It.IsAny<string>()), Times.Never);

          var saved = File.ReadAllText(manifest);
          root.CreateSubdirectory("src");
          await explorer.MoveItemAsync(folder, project);
          Assert.AreEqual(saved, File.ReadAllText(manifest));
          Assert.AreEqual(moved, folder.Path);
          Directory.Delete(src.FullName);
          await explorer.MoveItemAsync(folder, project);
          Assert.AreEqual(original, editor.File!.TryGetLocalPath());
          Assert.Contains(folder, project.Children);
          Assert.IsEmpty(target.Children);
        }
        finally
        {
          window.Close();
          root.Delete(true);
        }
      });

  /// <summary>Protects project boundaries, restores failed moves and persists a previously unlisted empty folder.</summary>
  [TestMethod]
  public async Task MoveProjectFolderValidatesManifestAsync() => await HeadlessTest.RunAsync(async () =>
      {
        var root = Directory.CreateTempSubdirectory();
        using var files = new WorkspaceFixture();
        using var shell = new MainWindowViewModel(new EditorViewModel(), files.Dialogs.Object);
        var explorer = shell.SolutionExplorer;
        try
        {
          var solution = Path.Combine(root.FullName, "App.zero");
          var manifest = Path.Combine(root.FullName, "App.zproj");
          var source = root.CreateSubdirectory("src").CreateSubdirectory("empty");
          var destination = Path.Combine(root.FullName, "empty");
          File.WriteAllText(solution, """<Solution><Project Path="App.zproj"/><Project Path="Other.zproj"/></Solution>""");
          File.WriteAllText(manifest, """<Project><Entry Path="main.zasm"/><Folder Path="src"/></Project>""");
          File.WriteAllText(Path.Combine(root.FullName, "Other.zproj"), """<Project><Entry Path="other.zasm"/></Project>""");
          await shell.OpenWorkspaceFileAsync(solution);
          var projects = explorer.Roots.Single().Children;
          var project = projects[0];
          var parent = project.Children.Single(n => n.CanExpand);
          await parent.LoadChildrenAsync();
          var folder = parent.Children.Single();
          Assert.IsFalse(explorer.CanMoveItem(folder, projects[1]));
          Assert.IsFalse(explorer.CanMoveItem(folder, explorer.Roots.Single()));
          Assert.IsTrue(explorer.CanMoveItem(folder, project));

          var saved = File.ReadAllText(manifest);
          File.WriteAllText(manifest, "<broken>");
          await explorer.MoveItemAsync(folder, project);
          Assert.IsTrue(Directory.Exists(source.FullName));
          Assert.IsFalse(Directory.Exists(destination));
          Assert.AreSame(folder, parent.Children.Single());
          Assert.AreEqual(source.FullName, folder.Path);

          File.WriteAllText(manifest, saved);
          await explorer.MoveItemAsync(folder, project);
          Assert.IsTrue(Directory.Exists(destination));
          Assert.IsFalse(Directory.Exists(source.FullName));
          var reopened = shell.Workspaces.Load(manifest).Root;
          Assert.Contains(n => n.CanExpand && n.Path == destination, reopened.Children);
        }
        finally
        {
          root.Delete(true);
        }
      });

  /// <summary>Checks unique inline folder names and focus-loss confirmation in a loose workspace.</summary>
  [TestMethod]
  public async Task NewFolderSelectsUniqueNameAndCommitsOnFocusLossAsync() => await HeadlessTest.RunAsync(async () =>
      {
        var root = Directory.CreateTempSubdirectory();
        using var files = new WorkspaceFixture();
        using var shell = new MainWindowViewModel(new EditorViewModel(), files.Dialogs.Object);
        var explorer = shell.SolutionExplorer;
        var view = new SolutionExplorerView { DataContext = explorer };
        var window = new Window { Content = view, Width = 500, Height = 600 };
        try
        {
          root.CreateSubdirectory("New Folder");
          explorer.LoadFolder(root.FullName);
          var parent = explorer.Roots.Single();
          await parent.LoadChildrenAsync();
          explorer.SelectedNode = parent;
          window.Show();
          window.UpdateLayout();
          explorer.CmdNewFolder!.Execute();
          window.UpdateLayout();
          Dispatcher.UIThread.RunJobs();

          var input = view.GetVisualDescendants()
            .OfType<TextBox>()
            .Single(t => t.Name == "RenameEditor" && t.IsEffectivelyVisible);

          Assert.AreEqual("New Folder (2)", input.SelectedText);
          Assert.IsTrue(view.GetVisualDescendants().OfType<Button>().First().Focus());

          for (var i = 0; shell.IsBusy && i < 500; i++)
            await Task.Delay(10, TestContext.CancellationToken);

          Assert.IsTrue(Directory.Exists(Path.Combine(root.FullName, "New Folder (2)")));
          Assert.HasCount(2, parent.Children);
        }
        finally
        {
          window.Close();
          root.Delete(true);
        }
      });

  /// <summary>Verifies the Prism rename dialog returns the entered filename only after confirmation.</summary>
  /// <param name="button">The modal dialog's completion button.</param>
  [TestMethod]
  [DataRow(ButtonResult.OK)]
  [DataRow(ButtonResult.Cancel)]
  public async Task RenameDialogReturnsEnteredNameOnConfirmationAsync(ButtonResult button)
  {
    var prism = new Mock<IDialogService>();
    DialogCallback? callback = null;
    prism.Setup(d => d.ShowDialog(nameof(EditorDialogView), It.IsAny<IDialogParameters>(), It.IsAny<DialogCallback>()))
      .Callback<string, IDialogParameters, DialogCallback>((_, parameters, completion) =>
      {
        var model = new EditorDialogViewModel();
        model.OnDialogOpened(parameters);

        Assert.IsTrue(model.IsRename);
        Assert.IsTrue(model.IsConfirmation);
        Assert.AreEqual("original.zasm", model.FileName);

        IDialogResult? result = null;
        DialogUtilities.InitializeListener(model, (IDialogResult value) => result = value);
        model.FileName = "renamed.zasm";

        if (button == ButtonResult.OK)
          model.CmdOk.Execute();
        else
          model.CmdCancel.Execute();

        Assert.AreEqual(button, result!.Result);

        if (button == ButtonResult.OK)
          Assert.AreEqual("renamed.zasm", result.Parameters.GetValue<string>(EditorDialogService.FileNameKey));

        callback = completion;
      });

    var pending = new EditorDialogService(prism.Object).RenameFileAsync("original.zasm");
    var result = new DialogResult(button);
    result.Parameters.Add(EditorDialogService.FileNameKey, "renamed.zasm");
    await callback!.Value.Invoke(result);

    Assert.AreEqual(button == ButtonResult.OK ? "renamed.zasm" : null, await pending);
  }

  /// <summary>Exercises inline folder rename, nested paths, dirty editors and protected startup sources.</summary>
  [TestMethod]
  public async Task RenameProjectFolderInlineAsync() => await HeadlessTest.RunAsync(async () =>
      {
        var root = Directory.CreateTempSubdirectory();
        using var files = new WorkspaceFixture();
        using var shell = new MainWindowViewModel(new EditorViewModel(), files.Dialogs.Object);
        var explorer = shell.SolutionExplorer;
        var view = new SolutionExplorerView { DataContext = explorer };
        var window = new Window { Content = view, Width = 500, Height = 600 };
        try
        {
          var manifest = Path.Combine(root.FullName, "App.zproj");
          var source = root.CreateSubdirectory("src.old");
          var nested = source.CreateSubdirectory("nested");
          var main = Path.Combine(nested.FullName, "main.zasm");
          File.WriteAllText(main, "original");
          File.WriteAllText(Path.Combine(nested.FullName, "lib.zasm"), "library");
          File.WriteAllText(manifest, """
          <Project>
            <Entry Path="src.old/nested/main.zasm" Point="start"/>
            <File Path="src.old/nested/lib.zasm"/>
            <Folder Path="src.old"/>
            <Folder Path="src.old/nested"/>
            <IncludeDirectory Path="src.old/nested"/>
            <File Path="src.old2/other.zasm"/>
          </Project>
          """);
          await shell.OpenWorkspaceFileAsync(manifest);
          await shell.OpenWorkspaceFileAsync(main);
          var editor = shell.ActiveDocument!;
          editor.Editor.Text = "unsaved";
          var project = explorer.Roots.Single();
          var folder = project.Children.Single(n => n.Name == "src.old");
          window.Show();
          window.UpdateLayout();
          explorer.SelectedNode = folder;
          Assert.IsTrue(explorer.CmdRenameItem.CanExecute(folder));
          explorer.CmdRenameItem.Execute(folder);
          Dispatcher.UIThread.RunJobs();
          var input = view.GetVisualDescendants().OfType<TextBox>()
            .Single(t => t.Name == "RenameEditor" && t.IsEffectivelyVisible);
          Assert.AreEqual("src.old", input.SelectedText);
          window.KeyTextInput("src");
          window.KeyPressQwerty(PhysicalKey.Enter, RawInputModifiers.None);
          window.KeyReleaseQwerty(PhysicalKey.Enter, RawInputModifiers.None);
          Dispatcher.UIThread.RunJobs();
          var path = Path.Combine(root.FullName, "src", "nested");
          var moved = Path.Combine(path, "main.zasm");
          Assert.AreEqual(moved, editor.File!.TryGetLocalPath());
          Assert.IsTrue(editor.Editor.IsModified);
          Assert.AreEqual("unsaved", editor.Editor.Text);
          Assert.IsTrue(File.Exists(moved));
          Assert.IsFalse(Directory.Exists(source.FullName));
          var loaded = shell.Workspaces.Load(manifest).StartupProject!;
          Assert.AreEqual(moved, loaded.EntryPath);
          Assert.AreEqual(path, loaded.Options.IncludeDirectories.Single());
          Assert.Contains(Path.Combine(path, "lib.zasm"), loaded.Files);
          Assert.Contains("src.old2/other.zasm", File.ReadAllText(manifest));
          Assert.DoesNotContain("src.old/", File.ReadAllText(manifest));
          await folder.LoadChildrenAsync();
          var child = folder.Children.Single();
          await child.LoadChildrenAsync();
          Assert.AreEqual(moved, child.Children.Single(n => n.IsProjectEntry).Path);
          files.Dialogs.Verify(d => d.ShowMessageAsync(It.IsAny<string>(), It.IsAny<string>()), Times.Never);

          explorer.SelectedNode = folder;
          explorer.CmdDeleteFile!.Execute();
          Assert.IsTrue(File.Exists(moved));
          files.Dialogs.Verify(d => d.ConfirmDeleteFolderAsync(It.IsAny<string>(), It.IsAny<bool>()), Times.Never);
        }
        finally
        {
          window.Close();
          root.Delete(true);
        }
      });

  /// <summary>Verifies renaming preserves dirty text and undo history and redirects subsequent saves to the new filename.</summary>
  [TestMethod]
  public async Task RenameRetargetsDirtyDocumentAndSaveAsync()
  {
    await HeadlessTest.RunAsync(async () =>
    {
      using var fixture = new WorkspaceFixture();
      var dialogs = fixture.Dialogs;
      var shell = new MainWindowViewModel(new EditorViewModel(), dialogs.Object);

      await shell.OpenWorkspaceFileAsync(fixture.Original);

      var document = shell.ActiveDocument!;
      document.Editor.Text = "unsaved text";
      var textDocument = document.Editor.Document;
      var node = new WorkspaceNode(fixture.Original, false);

      await shell.RenameWorkspaceFileAsync(node, "renamed.zasm");

      Assert.IsFalse(File.Exists(fixture.Original));
      Assert.AreEqual("original", File.ReadAllText(fixture.Renamed));
      Assert.AreEqual(fixture.Renamed, node.Path);
      Assert.AreEqual("renamed.zasm", node.Name);
      Assert.AreEqual(fixture.Renamed, document.File!.TryGetLocalPath());
      Assert.AreEqual("renamed.zasm*", document.DisplayTitle);
      Assert.AreSame(textDocument, document.Editor.Document);

      document.Editor.Document.UndoStack.Undo();
      Assert.AreEqual("original", document.Editor.Text);
      Assert.IsFalse(document.Editor.IsModified);

      document.Editor.Document.UndoStack.Redo();
      Assert.AreEqual("unsaved text", document.Editor.Text);

      var finished = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
      PropertyChangedEventHandler changed = (_, e) =>
      {
        if (e.PropertyName == nameof(shell.IsBusy) && !shell.IsBusy)
          finished.TrySetResult();
      };

      shell.PropertyChanged += changed;

      try
      {
        shell.CmdSave.Execute();
        await finished.Task.WaitAsync(TimeSpan.FromSeconds(5));
      }
      finally
      {
        shell.PropertyChanged -= changed;
      }

      Assert.AreEqual("unsaved text", File.ReadAllText(fixture.Renamed));
      Assert.IsFalse(File.Exists(fixture.Original));
      Assert.IsFalse(document.Editor.IsModified);

      dialogs.Verify(d => d.ShowMessageAsync(It.IsAny<string>(), It.IsAny<string>()), Times.Never);
      dialogs.Verify(d => d.RenameFileAsync(It.IsAny<string>()), Times.Never);
    });
  }

  /// <summary>Checks the rendered solution title, distinct file icons, and updates after a rename.</summary>
  [TestMethod]
  public async Task TreeShowsSolutionTitleAndFileIconsAsync()
  {
    await HeadlessTest.RunAsync(() =>
    {
      var model = new SolutionExplorerViewModel(new Prism.Commands.DelegateCommand(() => { }),
        _ => Task.CompletedTask);
      var assembly = new WorkspaceNode("main.ZASM", false);
      var source = new WorkspaceNode("main.zsrc", false);
      var project = WorkspaceNode.CreateGroup("App.zproj", "App.zproj", [assembly, source]);

      project.IsProject = true;

      var solution = WorkspaceNode.CreateGroup("App.Core.zero", "App.Core.zero", [project]);

      solution.IsSolution = true;
      model.Roots.Add(solution);

      var view = new SolutionExplorerView { DataContext = model };
      var window = new Window { Content = view, Width = 500, Height = 400 };

      try
      {
        window.Show();
        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();
        var labels = view
          .GetVisualDescendants()
          .OfType<TextBlock>()
          .Where(text => text.Name == "FileNameText")
          .ToDictionary(text => (WorkspaceNode)text.DataContext!);

        Assert.AreEqual("Solution 'App.Core'", labels[solution].Text);
        Assert.AreEqual("App.Core.zero", solution.Name);
        Assert.AreEqual("App.zproj", labels[project].Text);
        Assert.AreEqual("App.Core.zero", new WorkspaceNode("App.Core.zero", false).DisplayName);

        var images = view.GetVisualDescendants().OfType<Image>().ToDictionary(image => (WorkspaceNode)image.DataContext!);
        Assert.HasCount(4, images.Values.Select(image => image.Source).OfType<Avalonia.Media.Imaging.Bitmap>().Distinct());

        assembly.UpdateFilePath("other.zsrc");

        Dispatcher.UIThread.RunJobs();
        Assert.AreEqual("other.zsrc", labels[assembly].Text);
        Assert.AreSame(images[source].Source, images[assembly].Source);
      }
      finally
      {
        window.Close();
      }
    });
  }

  /// <summary>Verifies canceled, invalid, colliding, and unresolvable renames preserve the original file and node.</summary>
  /// <param name="scenario">The cancellation or rename failure to simulate.</param>
  [TestMethod]
  [DataRow("cancel")]
  [DataRow("invalid")]
  [DataRow("collision")]
  [DataRow("unresolvable")]
  public async Task UnsuccessfulRenamePreservesOriginalAsync(string scenario)
  {
    using var fixture = new WorkspaceFixture();
    string? name = scenario switch
    {
      "cancel" => null,
      "invalid" => "../escape.zasm",
      _ => "renamed.zasm",
    };

    fixture.Dialogs.Setup(d => d.RenameFileAsync(It.IsAny<string>())).ReturnsAsync(name);

    if (scenario == "collision")
      File.WriteAllText(fixture.Renamed, "existing destination");

    var shell = new MainWindowViewModel(new EditorViewModel(), fixture.Dialogs.Object);
    await shell.OpenWorkspaceFileAsync(fixture.Original);

    if (scenario == "unresolvable")
      fixture.Dialogs.Setup(d => d.GetLocalFileAsync(fixture.Renamed)).ReturnsAsync((IStorageFile?)null);

    var node = new WorkspaceNode(fixture.Original, false);

    await shell.RenameWorkspaceFileAsync(node);

    Assert.AreEqual("original", File.ReadAllText(fixture.Original));
    Assert.AreEqual(fixture.Original, node.Path);
    Assert.AreEqual(fixture.Original, shell.ActiveDocument!.File!.TryGetLocalPath());

    if (scenario == "collision")
      Assert.AreEqual("existing destination", File.ReadAllText(fixture.Renamed));
    else
      Assert.IsFalse(File.Exists(fixture.Renamed));

    fixture.Dialogs.Verify(d => d.ShowMessageAsync(It.IsAny<string>(), It.IsAny<string>()), scenario == "cancel" ? Times.Never() : Times.Once());
  }

  /// <summary>Owns temporary source files and storage-provider mocks for workspace rename tests.</summary>
  private sealed class WorkspaceFixture : IDisposable
  {
    private readonly string _root = Directory.CreateTempSubdirectory("zero-workspace-actions-").FullName;

    /// <summary>Creates an original source file and configures local storage access and rename prompts.</summary>
    public WorkspaceFixture()
    {
      File.WriteAllText(Original, "original");
      Dialogs.Setup(d => d.RenameFileAsync(It.IsAny<string>())).ReturnsAsync("renamed.zasm");
      Dialogs.Setup(d => d.ShowMessageAsync(It.IsAny<string>(), It.IsAny<string>())).Returns(Task.CompletedTask);
      Dialogs.Setup(d => d.GetLocalFileAsync(It.IsAny<string>())).ReturnsAsync((string path) =>
      {
        var file = new Mock<IStorageFile>();
        file.SetupGet(f => f.Path).Returns(new Uri(path));
        file.SetupGet(f => f.Name).Returns(Path.GetFileName(path));
        file.Setup(f => f.OpenReadAsync()).ReturnsAsync(() => (Stream)File.OpenRead(path));
        file.Setup(f => f.OpenWriteAsync()).ReturnsAsync(() => (Stream)File.OpenWrite(path));
        return file.Object;
      });
    }

    /// <summary>Gets the dialog and storage-provider mocks used by the workspace shell.</summary>
    public Mock<IEditorDialogService> Dialogs { get; } = new();

    /// <summary>Gets the original source file's absolute path.</summary>
    public string Original => Path.Combine(_root, "original.zasm");

    /// <summary>Gets the rename destination's absolute path.</summary>
    public string Renamed => Path.Combine(_root, "renamed.zasm");

    /// <summary>Deletes only the known fixture files and its empty temporary directory.</summary>
    public void Dispose()
    {
      File.Delete(Original);
      File.Delete(Renamed);
      Directory.Delete(_root);
    }
  }
}
