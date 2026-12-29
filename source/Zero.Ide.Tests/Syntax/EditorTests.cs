// Copyright Xeno Innovations, Inc. 2026
// See the LICENSE file in the project root for more information.

using System;
using System.ComponentModel;
using System.IO;
using System.Text;
using System.Threading.Tasks;
using Avalonia.Platform.Storage;
using Moq;
using Prism.Commands;
using Zero.Ide.Services.Dialogs;
using Zero.Ide.Tests.Helpers;
using Zero.Ide.ViewModels;
using Zero.Ide.ViewModels.Editor;

namespace Zero.Ide.Tests.Syntax;

[TestClass]
public class EditorTests
{
  private static readonly string[] UpdateSaveAction = new[] { "updated ✦", "saved again β" };

  [TestMethod]
  public async Task CancelClosePreservesDocumentAsync()
  {
    var dialogs = new Mock<IEditorDialogService>();
    dialogs.Setup(d => d.ConfirmSaveAsync("Untitled")).ReturnsAsync(SaveChangesChoice.Cancel);
    var editor = new EditorViewModel { Text = "unsaved" };
    var shell = new MainWindowViewModel(editor, dialogs.Object);

    Assert.IsFalse(await shell.CanCloseAsync());
    Assert.AreEqual("unsaved", editor.Text);
    Assert.IsTrue(editor.IsModified);
    Assert.IsFalse(shell.IsBusy);
  }

  [TestMethod]
  public async Task CancelSavePickerPreventsClosingAsync()
  {
    var dialogs = new Mock<IEditorDialogService>();
    dialogs.Setup(d => d.ConfirmSaveAsync("Untitled")).ReturnsAsync(SaveChangesChoice.Save);
    dialogs.Setup(d => d.SaveFileAsync("Untitled")).ReturnsAsync((IStorageFile?)null);
    var editor = new EditorViewModel { Text = "unsaved" };
    var shell = new MainWindowViewModel(editor, dialogs.Object);
    Assert.IsFalse(await shell.CanCloseAsync());
    Assert.IsTrue(editor.IsModified);
  }

  [TestMethod]
  public async Task DiscardAllowsClosingWithoutSavingAsync()
  {
    var dialogs = new Mock<IEditorDialogService>();
    dialogs.Setup(d => d.ConfirmSaveAsync("Untitled")).ReturnsAsync(SaveChangesChoice.Discard);
    var shell = new MainWindowViewModel(new EditorViewModel { Text = "unsaved" }, dialogs.Object);
    Assert.IsTrue(await shell.CanCloseAsync());
    dialogs.Verify(d => d.SaveFileAsync(It.IsAny<string>()), Times.Never);
  }

  [TestMethod]
  public void DocumentEditsAndUndoUpdateModifiedState()
  {
    var editor = new EditorViewModel();
    editor.Load("mov eax, 1", "sample.zasm");
    editor.Document.Insert(editor.Document.TextLength, "\nret");
    Assert.IsTrue(editor.IsModified);
    Assert.AreEqual("mov eax, 1\nret", editor.Text);

    editor.Document.UndoStack.Undo();
    Assert.IsFalse(editor.IsModified);
    Assert.AreEqual("mov eax, 1", editor.Text);
  }

  [TestMethod]
  [DataRow(false)]
  [DataRow(true)]
  public async Task ExternalChangesBlockSaveAndAllowSavingACopyAsync(bool deleted) => await HeadlessTest.RunAsync(async () =>
  {
    using var fixture = new TemporaryDirectory();
    var path = Path.Combine(fixture.Path, "sample.txt");
    var copy = Path.Combine(fixture.Path, "copy.txt");
    File.WriteAllText(path, "original");
    var timestamp = File.GetLastWriteTimeUtc(path);

    var dialogs = new Mock<IEditorDialogService>();
    dialogs.Setup(d => d.GetLocalFileAsync(path)).ReturnsAsync(LocalTestFile.Create(path).Object);
    dialogs.Setup(d => d.ConfirmSaveAsync("sample.txt")).ReturnsAsync(SaveChangesChoice.Save);
    dialogs.Setup(d => d.SaveFileAsync("sample.txt")).ReturnsAsync(LocalTestFile.Create(copy).Object);
    dialogs.Setup(d => d.ShowMessageAsync(It.IsAny<string>(), It.IsAny<string>())).Returns(Task.CompletedTask);

    using var shell = new MainWindowViewModel(new EditorViewModel(), dialogs.Object);
    await shell.OpenWorkspaceFileAsync(path);
    shell.Editor.Text = "editor edit";

    if (deleted)
      File.Delete(path);
    else
    {
      File.WriteAllText(path, "external");
      File.SetLastWriteTimeUtc(path, timestamp);
    }

    Assert.IsFalse(await shell.CanCloseAsync());
    Assert.IsTrue(shell.Editor.IsModified);
    dialogs.Verify(d => d.ShowMessageAsync("Unable to close document", It.Is<string>(m => m.Contains("changed on disk"))), Times.Once);
    if (deleted)
      Assert.IsFalse(File.Exists(path));
    else
      Assert.AreEqual("external", File.ReadAllText(path));

    await SaveWithCommandAsync(shell, shell.CmdSaveAs);
    Assert.AreEqual("editor edit", File.ReadAllText(copy));
    Assert.IsFalse(shell.Editor.IsModified);
  });

  [TestMethod]
  public async Task FailedWritePreservesOriginalFileAndModifiedStateAsync() => await HeadlessTest.RunAsync(async () =>
  {
    using var fixture = new TemporaryDirectory();
    var path = Path.Combine(fixture.Path, "sample.zasm");
    File.WriteAllText(path, "original contents");

    var file = LocalTestFile.Create(path);
    var dialogs = new Mock<IEditorDialogService>();
    dialogs.Setup(d => d.GetLocalFileAsync(path)).ReturnsAsync(file.Object);
    dialogs.Setup(d => d.ConfirmSaveAsync("sample.zasm")).ReturnsAsync(SaveChangesChoice.Save);
    dialogs.Setup(d => d.ShowMessageAsync(It.IsAny<string>(), It.IsAny<string>())).Returns(Task.CompletedTask);

    using var shell = new MainWindowViewModel(new EditorViewModel(), dialogs.Object);
    await shell.OpenWorkspaceFileAsync(path);
    // The unmatched surrogate fails encoding after the temporary file is opened.
    shell.Editor.Text = new string('x', 4096) + "\uD800";

    Assert.IsFalse(await shell.CanCloseAsync());
    Assert.AreEqual("original contents", File.ReadAllText(path));
    Assert.AreSequenceEqual(new[] { path }, Directory.GetFiles(fixture.Path));
    Assert.IsTrue(shell.Editor.IsModified);
    Assert.IsFalse(shell.IsBusy);

    dialogs.Verify(d => d.ShowMessageAsync("Unable to close document", It.IsAny<string>()), Times.Once);
  });

  [TestMethod]
  public void LoadingAnotherFileReplacesDocumentAndClearsUndoHistory()
  {
    var editor = new EditorViewModel();
    editor.Document.Insert(0, "previous file");
    var previous = editor.Document;
    editor.Load("new file", "new.zasm");

    Assert.AreNotSame(previous, editor.Document);
    Assert.IsFalse(editor.Document.UndoStack.CanUndo);
    Assert.AreEqual("new file", editor.Text);

    previous.Insert(0, "old edit");
    Assert.IsFalse(editor.IsModified);
  }

  [TestMethod]
  public void NewDocumentResetsNameModifiedStateAndRevision()
  {
    var editor = new EditorViewModel();
    editor.Load("original", "sample.zasm");
    editor.Text = "changed";

    var revision = editor.Revision;
    editor.Load(string.Empty, "Untitled");

    Assert.AreEqual(string.Empty, editor.Text);
    Assert.AreEqual("Untitled", editor.FileName);
    Assert.IsFalse(editor.IsModified);
    Assert.IsGreaterThan(revision, editor.Revision);
  }

  [TestMethod]
  public void RevertingTextClearsModifiedState()
  {
    var editor = new EditorViewModel();
    editor.Load("original", "sample.zasm");
    editor.Text = "changed";
    Assert.IsTrue(editor.IsModified);

    editor.Text = "original";
    Assert.IsFalse(editor.IsModified);
  }

  [TestMethod]
  [DataRow(65001, false)]
  [DataRow(65001, true)]
  [DataRow(1200, true)]
  [DataRow(1201, true)]
  [DataRow(12000, true)]
  [DataRow(12001, true)]
  public async Task SavePreservesUnicodeEncodingAndPreambleAsync(int codePage, bool bom) => await HeadlessTest.RunAsync(async () =>
  {
    using var fixture = new TemporaryDirectory();
    var path = Path.Combine(fixture.Path, "encoded.txt");
    var encoding = bom ? Encoding.GetEncoding(codePage) : new UTF8Encoding(encoderShouldEmitUTF8Identifier: false);
    File.WriteAllBytes(path, [.. encoding.GetPreamble(), .. encoding.GetBytes("original α")]);

    var dialogs = new Mock<IEditorDialogService>();
    dialogs.Setup(d => d.GetLocalFileAsync(path)).ReturnsAsync(LocalTestFile.Create(path).Object);

    using var shell = new MainWindowViewModel(new EditorViewModel(), dialogs.Object);
    await shell.OpenWorkspaceFileAsync(path);
    Assert.AreEqual("original α", shell.Editor.Text);

    foreach (var text in UpdateSaveAction)
    {
      shell.Editor.Text = text;
      await SaveWithCommandAsync(shell, shell.CmdSave);
      byte[] expected = [.. encoding.GetPreamble(), .. encoding.GetBytes(text)];
      Assert.AreSequenceEqual(expected, File.ReadAllBytes(path));
      Assert.IsFalse(shell.Editor.IsModified);
    }
  });

  [TestMethod]
  public async Task SaveReplacesOldContentsAndMarksDocumentSavedAsync() => await HeadlessTest.RunAsync(async () =>
  {
    using var fixture = new TemporaryDirectory();
    var path = Path.Combine(fixture.Path, "sample.zasm");
    File.WriteAllText(path, "previous contents much longer than new contents");
    var file = LocalTestFile.Create(path);

    var dialogs = new Mock<IEditorDialogService>();
    dialogs.Setup(d => d.ConfirmSaveAsync("Untitled")).ReturnsAsync(SaveChangesChoice.Save);
    dialogs.Setup(d => d.SaveFileAsync("Untitled")).ReturnsAsync(file.Object);

    var editor = new EditorViewModel { Text = "short" };
    using var shell = new MainWindowViewModel(editor, dialogs.Object);

    Assert.IsTrue(await shell.CanCloseAsync());
    Assert.AreEqual("short", File.ReadAllText(path));
    Assert.IsFalse(editor.IsModified);
    Assert.AreEqual("sample.zasm — Zero IDE", shell.Title);
  });

  [TestMethod]
  public void SavingSnapshotDoesNotMarkLaterEditsAsSaved()
  {
    var editor = new EditorViewModel { Text = "newer edits" };
    editor.MarkSaved("sample.zasm", "saved snapshot");
    Assert.IsTrue(editor.IsModified);
  }

  private static async Task SaveWithCommandAsync(MainWindowViewModel shell, DelegateCommand command)
  {
    var completed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
    PropertyChangedEventHandler changed = (_, e) =>
    {
      if (e.PropertyName == nameof(shell.IsBusy) && !shell.IsBusy)
        completed.TrySetResult();
    };

    shell.PropertyChanged += changed;

    try
    {
      command.Execute();
      await completed.Task.WaitAsync(TimeSpan.FromSeconds(5));
    }
    finally
    {
      shell.PropertyChanged -= changed;
    }
  }
}
