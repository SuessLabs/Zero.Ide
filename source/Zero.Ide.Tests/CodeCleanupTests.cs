// Copyright Xeno Innovations, Inc. 2026
// See the LICENSE file in the project root for more information.

using System;
using System.IO;
using System.Threading.Tasks;
using Avalonia.Platform.Storage;
using Moq;
using Zero.Ide.Core.Models;
using Zero.Ide.Core.Services;
using Zero.Ide.Extensibility.Formatting;
using Zero.Ide.Services.Dialogs;
using Zero.Ide.Tests.Helpers;
using Zero.Ide.ViewModels;
using Zero.Ide.ViewModels.Editor;

namespace Zero.Ide.Tests;

[TestClass]
public class CodeCleanupTests
{
  [TestMethod]
  public async Task CancelledSaveDoesNotCleanDocumentAsync()
  {
    var editor = CreateEditor(true);
    editor.Text = "ret \t";

    var dialogs = new Mock<IEditorDialogService>();
    dialogs.Setup(d => d.ConfirmSaveAsync("Untitled")).ReturnsAsync(SaveChangesChoice.Save);
    dialogs.Setup(d => d.SaveFileAsync("Untitled")).ReturnsAsync((IStorageFile?)null);

    var shell = new MainWindowViewModel(editor, dialogs.Object);

    Assert.IsFalse(await shell.CanCloseAsync());
    Assert.AreEqual("ret \t", editor.Text);
  }

  [TestMethod]
  [DataRow("  mov eax, 1 \t\r\n\tret\t\n \t\rfinal  ", "  mov eax, 1\r\n\tret\n\rfinal")]
  [DataRow(" \t\r\n  \n", "\r\n\n")]
  [DataRow("", "")]
  public void CleanupPreservesIndentationAndLineEndingsAndIsOneUndoStep(string input, string expected)
  {
    var editor = new EditorViewModel();
    editor.Load(input, "sample.zasm");
    var document = editor.Document;
    editor.TrimTrailingWhitespace();
    Assert.AreSame(document, editor.Document);
    Assert.AreEqual(expected, editor.Text);

    if (input != expected)
    {
      document.UndoStack.Undo();
      Assert.AreEqual(input, editor.Text);
      Assert.IsFalse(document.UndoStack.CanUndo);

      document.UndoStack.Redo();
      Assert.AreEqual(expected, editor.Text);
    }
    else
    {
      Assert.IsFalse(document.UndoStack.CanUndo);
    }
  }

  [TestMethod]
  public async Task FailedSaveKeepsCleanedDocumentDirtyAndUndoableAsync()
  {
    var editor = CreateEditor(true);
    editor.Text = "ret \t";

    using var fixture = new TemporaryDirectory();
    var file = LocalTestFile.Create(Path.Combine(fixture.Path, "missing-folder", "sample.zasm"));

    var dialogs = new Mock<IEditorDialogService>();
    dialogs.Setup(d => d.ConfirmSaveAsync("Untitled")).ReturnsAsync(SaveChangesChoice.Save);
    dialogs.Setup(d => d.SaveFileAsync("Untitled")).ReturnsAsync(file.Object);
    dialogs.Setup(d => d.ShowMessageAsync(It.IsAny<string>(), It.IsAny<string>())).Returns(Task.CompletedTask);

    var shell = new MainWindowViewModel(editor, dialogs.Object);

    Assert.IsFalse(await shell.CanCloseAsync());
    Assert.AreEqual("ret", editor.Text);
    Assert.IsTrue(editor.IsModified);

    editor.Document.UndoStack.Undo();
    Assert.AreEqual("ret \t", editor.Text);
  }

  /// <summary>Verifies that formatting uses the project style and only records actual edits.</summary>
  [TestMethod]
  public void FormatUsesProjectSettingsAndCreatesOneUndoStep()
  {
    using var editor = new EditorViewModel();
    editor.Load("ret  ", "main.zasm");

    var style = new CodeFormattingOptions(88, 4, 2, "LF", true, true);
    editor.ProjectFormatting = style;

    var formatter = new Mock<ICodeFormatter>(MockBehavior.Strict);
    formatter.Setup(f => f.Format("ret  ", style)).Returns("ret");
    formatter.Setup(f => f.Format("ret", style)).Returns("ret");

    editor.Format(formatter.Object);
    editor.Format(formatter.Object);
    Assert.AreEqual("ret", editor.Text);

    editor.Document.UndoStack.Undo();
    Assert.AreEqual("ret  ", editor.Text);
    Assert.IsFalse(editor.Document.UndoStack.CanUndo);
  }

  [TestMethod]
  [DataRow(true, false)]
  [DataRow(true, true)]
  [DataRow(false, false)]
  public async Task SaveCommandsRespectCleanupPreferenceAsync(bool enabled, bool saveAs) =>
    await HeadlessTest.RunAsync(async () =>
    {
      const string original = "  mov eax, 1  \r\n\tret\t";
      var expected = enabled ? "  mov eax, 1\r\n\tret" : original;
      var editor = CreateEditor(enabled);
      editor.Load(original, "sample.zasm");

      using var fixture = new TemporaryDirectory();
      var path = Path.Combine(fixture.Path, "sample.zasm");
      var file = LocalTestFile.Create(path);

      var dialogs = new Mock<IEditorDialogService>();
      dialogs.Setup(d => d.SaveFileAsync("sample.zasm")).ReturnsAsync(file.Object);

      var shell = new MainWindowViewModel(editor, dialogs.Object);
      var completed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
      shell.PropertyChanged += (_, e) =>
      {
        if (e.PropertyName == nameof(shell.IsBusy) && !shell.IsBusy)
          completed.TrySetResult();
      };

      (saveAs ? shell.CmdSaveAs : shell.CmdSave).Execute();
      await completed.Task.WaitAsync(TimeSpan.FromSeconds(5));

      Assert.AreEqual(expected, File.ReadAllText(path));
      Assert.AreEqual(expected, editor.Text);
      Assert.IsFalse(editor.IsModified);

      if (enabled)
      {
        editor.Document.UndoStack.Undo();
        Assert.AreEqual(original, editor.Text);
        Assert.IsTrue(editor.IsModified);
      }
    });

  private static EditorViewModel CreateEditor(bool cleanupEnabled)
  {
    var settings = new Mock<ISettingsService>();
    settings.SetupGet(s => s.Ide)
            .Returns(IdeSettings.Default with { TrimTrailingWhitespaceOnSave = cleanupEnabled });

    return new EditorViewModel(settings.Object);
  }
}
