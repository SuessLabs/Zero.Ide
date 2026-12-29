// Copyright Xeno Innovations, Inc. 2026
// See the LICENSE file in the project root for more information.

using System.Linq;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using AvaloniaEdit.Document;
using Zero.Ide.Controls;
using Zero.Ide.Core.Text;
using Zero.Ide.ViewModels.Editor;
using Zero.Ide.Views.Editor;

namespace Zero.Ide.Tests;

[TestClass]
public sealed class EditorLineChangesTests
{
  [TestMethod]
  public async Task ClickingAGutterMarkerPreviewsAndRevertsOneUndoableChangeAsync()
  {
    await HeadlessTest.RunAsync(() =>
    {
      using var model = new EditorViewModel();
      model.Load("before\nuntouched", "example.txt");
      model.Text = "edited\nuntouched";
      var editor = new EditorView { DataContext = model };
      var window = new Window { Content = editor, Width = 600, Height = 350 };

      try
      {
        window.Show();
        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();

        var margin = editor.Editor.TextArea.LeftMargins.OfType<ChangeMargin>().Single();
        var line = editor.Editor.TextArea.TextView.VisualLines[0];
        var point = margin.TranslatePoint(new Point(4, line.VisualTop + line.Height / 2), window)!.Value;
        window.MouseDown(point, MouseButton.Left);
        window.MouseUp(point, MouseButton.Left);
        Dispatcher.UIThread.RunJobs();

        Assert.IsInstanceOfType<Flyout>(FlyoutBase.GetAttachedFlyout(margin));

        var flyout = (Flyout)FlyoutBase.GetAttachedFlyout(margin)!;
        var content = (StackPanel)flyout.Content!;
        var previews = (StackPanel)((ScrollViewer)content.Children[0]).Content!;
        Assert.AreEqual("before\n", ((SelectableTextBlock)((Border)((StackPanel)previews.Children[0]).Children[1]).Child!).Text);

        var button = content.Children.OfType<Button>().Single();
        button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Assert.AreEqual("before\nuntouched", model.Text);

        model.Document.UndoStack.Undo();
        Assert.AreEqual("edited\nuntouched", model.Text);
      }
      finally
      {
        window.Close();
      }
    });
  }

  [TestMethod]
  public void PreservesUnchangedLinesBetweenReplacementsAndMarksDeletionBoundaries()
  {
    const string original = "remove first\na\nb\nc\nd\ne\nremove last";
    const string edited = "a\nchanged b\nc\nchanged d\ne";
    var changes = EditorLineChanges.Compare(original, original, edited);

    Assert.IsTrue(changes.HasDeletionBefore(1));
    Assert.IsTrue(changes.IsUnsaved(2));
    Assert.IsFalse(changes.IsUnsaved(3));
    Assert.IsFalse(changes.HasDeletionBefore(3));
    Assert.IsTrue(changes.IsUnsaved(4));
    Assert.IsTrue(changes.HasDeletionBefore(6));
  }

  [TestMethod]
  public void RevertingRestoresTheCleanMargin()
  {
    var changes = EditorLineChanges.Compare("before\n", "before\n", "before\n");
    Assert.IsFalse(changes.IsSaved(1));
    Assert.IsFalse(changes.IsUnsaved(1));
    Assert.IsFalse(changes.HasDeletionBefore(1));

    var newlineOnly = EditorLineChanges.Compare("before\n", "before\n", "before");
    Assert.IsTrue(newlineOnly.IsUnsaved(1));
    Assert.IsFalse(newlineOnly.HasDeletionBefore(2));
  }

  [TestMethod]
  [DataRow("a\nb\nz", "A\nB\nz", "new\nA\nB\nz", 2, false, "new\na\nb\nz")]
  [DataRow("a\nb\nz", "A\nB\nz", "A\nunsaved\nz", 1, false, "a\nunsaved\nz")]
  [DataRow("a\nb\nz", "A\nB\nz", "A\nunsaved\nz", 2, false, "A\nB\nz")]
  [DataRow("a", "a", "a\nb", 2, false, "a")]
  [DataRow("a\nb", "a\nb", "a", 2, true, "a\nb")]
  [DataRow("a\nb", "a\nB", "a\nB\nnew", 2, false, "a\nb\nnew")]
  [DataRow("a\nb", "a\nb", "", 1, true, "a\nb")]
  [DataRow("a\nb\nc", "a\r\nb\r\nc", "a\r\nc", 2, true, "a\r\nb\r\nc")]
  [DataRow("before\n", "before\n", "before", 1, false, "before\n")]
  public void RevertRangePreservesOtherEditsAndLineEndings(
    string baseline, string saved, string current, int line, bool deletion, string expected)
  {
    var change = EditorLineChanges.Compare(baseline, saved, current).GetChange(line, deletion);
    Assert.IsNotNull(change);
    var document = new TextDocument(current);
    document.Replace(change.Offset, change.Length, change.Replacement);
    Assert.AreEqual(expected, document.Text);
  }

  [TestMethod]
  public void SeparatesUnsavedChangesFromSavedChangesAndMovesMarkersWithEdits()
  {
    var changes = EditorLineChanges.Compare("first\nbody\nlast", "first\nsaved\nlast", "inserted\nfirst\nsaved\nlast");
    Assert.IsTrue(changes.IsUnsaved(1));
    Assert.IsFalse(changes.IsSaved(2));
    Assert.IsTrue(changes.IsSaved(3));
    Assert.IsFalse(changes.IsUnsaved(3));

    var saved = EditorLineChanges.Compare("first\nbody\nlast", "inserted\nfirst\nsaved\nlast", "inserted\nfirst\nsaved\nlast");
    Assert.IsTrue(saved.IsSaved(1));
    Assert.IsFalse(saved.IsUnsaved(1));
    Assert.IsTrue(saved.IsSaved(3));
  }
}
