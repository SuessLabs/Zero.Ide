// Copyright 2026-2027 Xeno Innovations, Inc.
// See the LICENSE file in the project root for more information.
// File: EditorProductivityTests.cs

using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Threading;
using Moq;
using Prism.Dialogs;
using Zero.Ide.Addins;
using Zero.Ide.Core.Services;
using Zero.Ide.Input;
using Zero.Ide.Services.Dialogs;
using Zero.Ide.Tests.Helpers;
using Zero.Ide.ViewModels;
using Zero.Ide.ViewModels.Editor;
using Zero.Ide.ViewModels.Options;
using Zero.Ide.Views.Editor;
using Zero.Ide.Views.Options;

namespace Zero.Ide.Tests;

/// <summary>Verifies editor productivity commands, language contributions and shortcut persistence.</summary>
[TestClass]
[DoNotParallelize]
public class EditorProductivityTests
{
  /// <summary>Checks that bookmarks track line shifts and wrap across open tabs without editing the source.</summary>
  [TestMethod]
  public async Task BookmarksAsync() =>
    await HeadlessTest.RunAsync(async () =>
  {
    using var temp = new TemporaryDirectory();
    var dialogs = new Mock<IEditorDialogService>();
    dialogs.Setup(d => d.GetLocalFileAsync(It.IsAny<string>())).ReturnsAsync((string path) => LocalTestFile.Create(path).Object);

    using var shell = new MainWindowViewModel(new EditorViewModel(), dialogs.Object);

    foreach (var file in new[] { "one.zasm", "two.zasm" })
    {
      var path = Path.Combine(temp.Path, file);
      File.WriteAllText(path, "a\nb\nc");
      await shell.OpenWorkspaceFileAsync(path);

      shell.Editor.CaretLine = 2;
      shell.CmdToggleBookmark.Execute();
      Assert.IsFalse(shell.Editor.IsModified);
    }

    shell.Editor.Document.Insert(0, "first\n");
    Assert.IsTrue(shell.Editor.HasBookmark(3));

    shell.Editor.CaretLine = 3;
    shell.CmdNextBookmark.Execute();
    Assert.AreEqual("one.zasm", shell.Editor.FileName);
    Assert.AreEqual(2, shell.Editor.CaretLine);

    shell.CmdPreviousBookmark.Execute();
    Assert.AreEqual("two.zasm", shell.Editor.FileName);
    Assert.AreEqual(3, shell.Editor.CaretLine);

    shell.CmdClearBookmarks.Execute();
    Assert.IsTrue(shell.Documents.All(d => d.Editor.Bookmarks.Count == 0));
  });

  /// <summary>Allows shared prefixes while rejecting duplicate sequences and ambiguous single gestures.</summary>
  [TestMethod]
  public void ChordConflicts()
  {
    var page = new KeyboardOptionsViewModel();
    page.Selected = page.Rows.Single(r => r.Id == "NextBookmark");
    page.Assign(KeyboardShortcuts.Parse("Ctrl+K, Ctrl+N"));
    Assert.Contains("NextBookmark=Ctrl+K, Ctrl+N", page.Encode(0));

    page.Assign(KeyboardShortcuts.Parse("Ctrl+K"));
    Assert.ThrowsExactly<ArgumentException>(() => page.Encode(0));

    page.Assign(KeyboardShortcuts.Parse("Ctrl+K, Ctrl+K"));
    Assert.ThrowsExactly<ArgumentException>(() => page.Encode(0));

    var legacy = Core.Models.IdeSettings.Default with { ZeroShortcuts = "Find=Ctrl+K;Save=Ctrl+F7" };
    var migrated = KeyboardShortcuts.Read(legacy, false);
    Assert.AreEqual(KeyboardShortcuts.Parse("Ctrl+K"), migrated["Find"]);
    Assert.AreEqual(KeyboardShortcuts.Parse("Ctrl+F7"), migrated["Save"]);
    Assert.IsNull(migrated["ToggleBookmark"]);
  }

  /// <summary>Exercises both default chords, repeated key-down events and cancellation with a focused editor.</summary>
  /// <param name="visualStudio">Whether to activate the Visual Studio Based keyboard profile.</param>
  [TestMethod]
  [DataRow(false)]
  [DataRow(true)]
  public async Task ChordsAsync(bool visualStudio) =>
    await HeadlessTest.RunAsync(async () =>
  {
    using var temp = new TemporaryDirectory();
    var settings = new IniSettingsService(Path.Combine(temp.Path, "settings.ini"));
    settings.Save(settings.Ide with { VisualStudioKeyboard = visualStudio });

    using var shell = new MainWindowViewModel(new EditorViewModel(settings), Mock.Of<IEditorDialogService>(), settings);
    shell.Editor.Load("start:\n  ret", "main.zasm");

    var view = new EditorView(AddinHost.Default) { DataContext = shell.Editor };
    var window = new Window { Content = view, Width = 640, Height = 480 };

    try
    {
      KeyboardShortcuts.Attach(window, shell);
      window.Show();
      Dispatcher.UIThread.RunJobs();

      await WaitForFoldsAsync(view);
      view.Editor.TextArea.Focus();

      var status = shell.Status;
      window.KeyPressQwerty(PhysicalKey.K, RawInputModifiers.Control);
      window.KeyPressQwerty(PhysicalKey.K, RawInputModifiers.Control);

      Assert.IsFalse(shell.Editor.HasBookmark(1));
      Assert.Contains("Ctrl+K", shell.Status);

      window.KeyReleaseQwerty(PhysicalKey.K, RawInputModifiers.Control);
      Press(PhysicalKey.Escape, RawInputModifiers.None);
      Assert.AreEqual(status, shell.Status);

      Press(PhysicalKey.K);
      Assert.IsFalse(shell.Editor.HasBookmark(1));

      Press(PhysicalKey.K);
      Assert.IsTrue(shell.Editor.HasBookmark(1));

      Press(PhysicalKey.M);
      Assert.IsFalse(view.Folding!.AllFoldings.Single().IsFolded);

      Press(PhysicalKey.M);
      Assert.IsTrue(view.Folding.AllFoldings.Single().IsFolded);

      Press(PhysicalKey.K);
      Press(PhysicalKey.M);
      Assert.AreEqual(status, shell.Status);
      Assert.IsTrue(shell.Editor.HasBookmark(1));
      Assert.AreEqual("start:\n  ret", shell.Editor.Text);
    }
    finally
    {
      window.Close();
    }

    void Press(PhysicalKey key, RawInputModifiers modifiers = RawInputModifiers.Control)
    {
      window.KeyPressQwerty(key, modifiers);
      window.KeyReleaseQwerty(key, modifiers);
    }
  });

  /// <summary>Verifies profile defaults, captured key assignment, conflicts, live rebinding, reset and INI round trips.</summary>
  [TestMethod]
  public async Task KeyboardAsync() => await HeadlessTest.RunAsync(() =>
      {
        using var temp = new TemporaryDirectory();
        var file = Path.Combine(temp.Path, "settings.ini");
        var settings = new IniSettingsService(file);
        using var shell = new MainWindowViewModel(new EditorViewModel(settings), Mock.Of<IEditorDialogService>(), settings);

        var options = new OptionsDialogViewModel(settings);
        options.OnDialogOpened(new DialogParameters());

        var page = options.Keyboard;
        var view = new KeyboardOptionsView { DataContext = page };
        var capture = view.FindControl<TextBox>("Capture")!;
        var window = new Window { Content = view, Width = 640, Height = 480 };
        var editorView = new EditorView { DataContext = shell.Editor };
        var host = new Window { Content = editorView, Width = 640, Height = 480 };

        try
        {
          KeyboardShortcuts.Attach(host, shell);
          host.Show();
          window.Show();

          Dispatcher.UIThread.RunJobs();
          Assert.AreEqual(KeyboardShortcuts.Parse("Ctrl+B"), shell.Shortcuts["CompileBuild"]);

          page.Profile = 1;
          Assert.AreEqual(KeyboardShortcuts.Parse("Ctrl+Shift+B"), page.Rows.Single(r => r.Id == "CompileBuild").Gesture);

          page.Selected = page.Rows.Single(r => r.Id == "ToggleBookmark");
          capture.Focus();
          window.KeyPressQwerty(PhysicalKey.S, RawInputModifiers.Control);
          options.CmdApply.Execute();
          Assert.Contains("assigned", options.ErrorMessage);
          Assert.IsFalse(settings.Ide.VisualStudioKeyboard);

          window.KeyPressQwerty(PhysicalKey.F7, RawInputModifiers.Control);
          options.CmdApply.Execute();
          Assert.AreEqual("", options.ErrorMessage);
          Assert.AreEqual(KeyboardShortcuts.Parse("Ctrl+F7"), shell.Shortcuts["ToggleBookmark"]);
          Assert.Contains(b => b.Gesture == KeyGesture.Parse("Ctrl+F7") && b.Command == shell.CmdToggleBookmark, host.KeyBindings);
          Assert.DoesNotContain(b => b.Gesture == KeyGesture.Parse("Ctrl+F2"), host.KeyBindings);

          host.Activate();
          editorView.Editor.TextArea.Focus();
          Dispatcher.UIThread.RunJobs();
          Assert.IsTrue(shell.CmdToggleBookmark.CanExecute());

          host.KeyPressQwerty(PhysicalKey.F7, RawInputModifiers.Control);
          Assert.IsTrue(shell.Editor.HasBookmark(1));

          var saved = new IniSettingsService(file).Ide;
          Assert.IsTrue(saved.VisualStudioKeyboard);
          Assert.AreEqual(KeyboardShortcuts.Parse("Ctrl+F7"), KeyboardShortcuts.Read(saved, true)["ToggleBookmark"]);

          page.Profile = 0;
          page.Selected = page.Rows.Single(r => r.Id == "ToggleBookmark");
          page.CmdClear.Execute();
          options.CmdApply.Execute();
          Assert.IsNull(shell.Shortcuts["ToggleBookmark"]);

          page.CmdReset.Execute();
          options.CmdApply.Execute();
          Assert.AreEqual(KeyboardShortcuts.Parse("Ctrl+K, Ctrl+K"), shell.Shortcuts["ToggleBookmark"]);
          Assert.AreEqual(saved.VisualStudioShortcuts, settings.Ide.VisualStudioShortcuts);

          window.Activate();
          capture.Focus();
          window.KeyPressQwerty(PhysicalKey.K, RawInputModifiers.Control);
          window.KeyReleaseQwerty(PhysicalKey.K, RawInputModifiers.Control);
          window.KeyPressQwerty(PhysicalKey.B, RawInputModifiers.Control);
          window.KeyReleaseQwerty(PhysicalKey.B, RawInputModifiers.Control);
          options.CmdApply.Execute();
          Assert.AreEqual("", options.ErrorMessage);

          var reloaded = new IniSettingsService(file);
          Assert.AreEqual(KeyboardShortcuts.Parse("Ctrl+K, Ctrl+B"), KeyboardShortcuts.Read(reloaded.Ide, false)["ToggleBookmark"]);

          host.Activate();
          editorView.Editor.TextArea.Focus();
          Dispatcher.UIThread.RunJobs();

          host.KeyPressQwerty(PhysicalKey.K, RawInputModifiers.Control);
          host.KeyReleaseQwerty(PhysicalKey.K, RawInputModifiers.Control);
          host.KeyPressQwerty(PhysicalKey.B, RawInputModifiers.Control);
          host.KeyReleaseQwerty(PhysicalKey.B, RawInputModifiers.Control);
          Assert.IsFalse(shell.Editor.HasBookmark(1));
        }
        finally
        {
          window.Close();
          host.Close();
        }
      });

  /// <summary>Exercises the add-in fold parser, native folding manager, snippet expansion and document recycling.</summary>
  /// <param name="file">Registered source file name.</param>
  /// <param name="text">Sample with two foldable blocks and a snippet shortcut.</param>
  /// <param name="expanded">Expected inserted text with indentation and CRLF preserved.</param>
  [TestMethod]
  [DataRow("main.zasm", "; comment:\r\nstart:\r\n  ret\r\nagain:\r\n  ret\r\n  proc", "  procedure:\r\n    \r\n    ret")]
  [DataRow("setup.nsi", "/*\r\nFunction skip\r\nFunctionEnd\r\n*/\r\nSection Test\r\n  !ifdef X\r\n  !endif\r\nSectionEnd\r\n  function", "  Function MyFunction\r\n    \r\n  FunctionEnd")]
  public async Task LanguageToolsAsync(string file, string text, string expanded) =>
    await HeadlessTest.RunAsync(async () =>
  {
    using var editor = new EditorViewModel();
    editor.Load(text, file);
    var view = new EditorView(AddinHost.Default) { DataContext = editor };
    var window = new Window { Content = view, Width = 640, Height = 480 };
    try
    {
      window.Show();
      Dispatcher.UIThread.RunJobs();
      await WaitForFoldsAsync(view);
      Assert.HasCount(2, view.Folding!.AllFoldings.ToList());

      editor.Fold(true);
      Assert.IsTrue(view.Folding.AllFoldings.All(f => f.IsFolded));

      window.Content = null;
      Assert.IsNull(view.Folding);

      window.Content = view;
      Dispatcher.UIThread.RunJobs();
      await WaitForFoldsAsync(view);
      Assert.IsTrue(view.Folding!.AllFoldings.All(f => f.IsFolded));

      editor.Fold(false);
      Assert.DoesNotContain(f => f.IsFolded, view.Folding.AllFoldings);

      view.Editor.CaretOffset = view.Editor.Document.TextLength;
      editor.InsertSnippet();
      Assert.EndsWith(expanded, editor.Text);
      Assert.AreEqual('\r', editor.Text[view.Editor.CaretOffset]);

      editor.Document.UndoStack.Undo();
      Assert.AreEqual(text, editor.Text);

      editor.Load("plain", "plain.txt");
      Dispatcher.UIThread.RunJobs();
      Assert.IsNull(view.Folding);

      editor.Load(text, file);
      Dispatcher.UIThread.RunJobs();
      await WaitForFoldsAsync(view);
    }
    finally
    {
      window.Close();
    }
  });

  /// <summary>Waits for a background parse to install regions on the dispatcher.</summary>
  /// <param name="view">Attached editor view.</param>
  private static async Task WaitForFoldsAsync(EditorView view)
  {
    for (var i = 0; i < 200 && view.Folding?.AllFoldings.Any() != true; i++)
      await Task.Delay(10);

    Assert.IsTrue(view.Folding?.AllFoldings.Any());
  }
}
