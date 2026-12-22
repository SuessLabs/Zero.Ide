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
