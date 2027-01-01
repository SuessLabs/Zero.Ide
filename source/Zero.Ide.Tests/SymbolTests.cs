// Copyright Xeno Innovations, Inc. 2026
// See the LICENSE file in the project root for more information.

using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Moq;
using Prism.Commands;
using Prism.Mvvm;
using Zero.Ide.Services.Dialogs;
using Zero.Ide.Tests.Helpers;
using Zero.Ide.ViewModels;
using Zero.Ide.ViewModels.Editor;
using Zero.Ide.Views;
using Zero.Ide.Views.Editor;

namespace Zero.Ide.Tests;

/// <summary>Exercises the installed language bindings through the editor commands and Find Results.</summary>
[TestClass]
[DoNotParallelize]
public class SymbolTests
{
  /// <summary>Separates NSIS function, variable, macro and preprocessor symbol namespaces.</summary>
  /// <param name="statement">Declaration or call containing the selected identifier.</param>
  /// <param name="use">Expected reference in the same namespace.</param>
  [TestMethod]
  [DataRow("Function Start", "Call Start")]
  [DataRow("!macro Start", "!insertmacro Start")]
  [DataRow("Var Start", "DetailPrint \"$Start\"")]
  [DataRow("!define Start 1", "DetailPrint \"${Start}\"")]
  public async Task InstallerAsync(string statement, string use) =>
    await HeadlessTest.RunAsync(async () =>
  {
    using var temp = new TemporaryDirectory();
    var source = Path.Combine(temp.Path, "setup.nsi");
    File.WriteAllText(source, $"{statement}\n{use}\n; Start\nDetailPrint \"Start\"");
    using var shell = Create("Launch");
    await shell.OpenWorkspaceFileAsync(source);

    shell.Editor.CaretColumn = statement.IndexOf("Start", StringComparison.Ordinal) + 1;
    await ExecuteAsync(shell, shell.CmdRenameSymbol);
    Assert.HasCount(2, shell.FindResults.Rows, shell.Status);

    await ExecuteAsync(shell, shell.FindResults.CmdApply);
    Assert.AreEqual($"{statement.Replace("Start", "Launch")}\n{use.Replace("Start", "Launch")}\n; Start\nDetailPrint \"Start\"", shell.Editor.Text);
  });

  /// <summary>Routes definition, reference and rename gestures through a focused AvaloniaEdit control.</summary>
  [TestMethod]
  public async Task KeyboardAsync() =>
    await HeadlessTest.RunAsync(async () =>
  {
    using var temp = new TemporaryDirectory();
    var source = Path.Combine(temp.Path, "main.zasm");

    File.WriteAllText(source, "call run\nrun: ret");

    using var shell = Create("launch");
    await shell.OpenWorkspaceFileAsync(source);

    ViewModelLocationProvider.SetDefaultViewModelFactory(type => type == typeof(MainWindowViewModel) ? shell : Activator.CreateInstance(type)!);
    MainWindow? window = null;

    try
    {
      window = new MainWindow();
      window.Show();
      Dispatcher.UIThread.RunJobs();

      window.UpdateLayout();

      var editor = window.GetVisualDescendants().OfType<EditorView>().Single(v => v.IsEffectivelyVisible).Editor;
      editor.TextArea.Focus();
      editor.CaretOffset = 6;
      window.KeyPressQwerty(PhysicalKey.F12, RawInputModifiers.None);
      await WaitAsync(shell);
      Assert.AreEqual(2, shell.Editor.CaretLine, shell.Status);

      window.KeyPressQwerty(PhysicalKey.F12, RawInputModifiers.Shift);
      await WaitAsync(shell);
      Assert.HasCount(2, shell.FindResults.Rows, shell.Status);

      editor.TextArea.Focus();
      window.KeyPressQwerty(PhysicalKey.F2, RawInputModifiers.None);
      await WaitAsync(shell);
      Assert.IsTrue(shell.FindResults.CanApply, shell.Status);
    }
    finally
    {
      shell.DockFactory.ApproveApplicationClose();
      window?.Close();
      Dispatcher.UIThread.RunJobs();
      ViewModelLocationProvider.SetDefaultViewModelFactory(type => Activator.CreateInstance(type)!);
    }
  });

  /// <summary>Finds a definition in a collapsed folder, honoring unsaved buffers and project exclusions.</summary>
  [TestMethod]
  public async Task NavigateAsync() =>
    await HeadlessTest.RunAsync(async () =>
  {
    using var temp = new TemporaryDirectory();
    var project = Path.Combine(temp.Path, "App.zproj");
    var source = Path.Combine(temp.Path, "main.zasm");
    var header = Path.Combine(Directory.CreateDirectory(Path.Combine(temp.Path, "src")).FullName, "lib.zh");

    File.WriteAllText(project, """<Project><Entry Path="main.zasm"/><ItemGroup><None Remove="skip.zh"/></ItemGroup></Project>""");
    File.WriteAllText(Path.Combine(temp.Path, "skip.zh"), "work: ret");
    File.WriteAllText(header, "; work\r\n  work: ret /* call work\r\nwork: */");
    File.WriteAllText(source, "ret");

    using var shell = Create();
    await shell.OpenWorkspaceFileAsync(project);
    await shell.OpenWorkspaceFileAsync(source);

    shell.Editor.Text = "call WORK ; work\nmsg db 'work', 0\ncall worker";
    shell.Editor.CaretColumn = 7;
    await ExecuteAsync(shell, shell.CmdFindAllReferences);

    Assert.HasCount(2, shell.FindResults.Rows, shell.Status);
    Assert.AreEqual(3, shell.FindResults.Rows.Single(row => row.Path == header).Column);

    await ExecuteAsync(shell, shell.CmdGoToDefinition);
    Assert.AreEqual(header, shell.Editor.LocalFilePath, shell.Status);
    Assert.AreEqual(2, shell.Editor.CaretLine);
    Assert.AreEqual(3, shell.Editor.CaretColumn);

    await ExecuteAsync(shell, shell.CmdNavigateBack);
    Assert.AreEqual(source, shell.Editor.LocalFilePath);
    Assert.AreEqual(7, shell.Editor.CaretColumn);

    await ExecuteAsync(shell, shell.CmdNavigateForward);
    Assert.AreEqual(header, shell.Editor.LocalFilePath);

    shell.Editor.Text = "other: ret";
    shell.Editor.CaretLine = 1;
    shell.Editor.CaretColumn = 1;
    await ExecuteAsync(shell, shell.CmdFindAllReferences);
    Assert.HasCount(1, shell.FindResults.Rows, shell.Status);
  });

  /// <summary>Resolves identical names in sibling projects using the active editor and ignores the explorer selection.</summary>
  [TestMethod]
  public async Task ProjectIsolationAsync() =>
    await HeadlessTest.RunAsync(async () =>
  {
    using var temp = new TemporaryDirectory();
    var solution = Path.Combine(temp.Path, "App.zero");
    File.WriteAllText(solution, """<Solution><Project Path="A/App.zproj"/><Project Path="B/App.zproj"/></Solution>""");

    foreach (var name in new[] { "A", "B" })
    {
      var folder = Directory.CreateDirectory(Path.Combine(temp.Path, name)).FullName;
      File.WriteAllText(Path.Combine(folder, "App.zproj"), """<Project><Entry Path="main.zasm"/></Project>""");
      File.WriteAllText(Path.Combine(folder, "main.zasm"), "call work");
      File.WriteAllText(Path.Combine(folder, "lib.zh"), "work: ret");
    }

    using var shell = Create("job");
    await shell.OpenWorkspaceFileAsync(solution);
    await shell.OpenWorkspaceFileAsync(Path.Combine(temp.Path, "B", "main.zasm"));
    shell.Editor.CaretColumn = 6;
    await ExecuteAsync(shell, shell.CmdRenameSymbol);
    Assert.HasCount(2, shell.FindResults.Rows, shell.Status);

    await ExecuteAsync(shell, shell.FindResults.CmdApply);
    Assert.AreEqual("work: ret", File.ReadAllText(Path.Combine(temp.Path, "A", "lib.zh")));
    Assert.AreEqual("job: ret", File.ReadAllText(Path.Combine(temp.Path, "B", "lib.zh")));
  });

  /// <summary>Prevents unsafe changes to imported, ambiguous, conflicting and invalid names.</summary>
  /// <param name="text">Editor text with the selected symbol on line one.</param>
  /// <param name="name">Requested replacement.</param>
  [TestMethod]
  [DataRow("call run\nrun: ret\nRUN: ret", "go")]
  [DataRow("call run\nrun: ret\ngo: ret", "GO")]
  [DataRow("call run\nrun: ret", "eax")]
  [DataRow("call run\n#IMPORT test.dll, run", "go")]
  public async Task RejectRenameAsync(string text, string name) =>
    await HeadlessTest.RunAsync(async () =>
  {
    using var temp = new TemporaryDirectory();
    var source = Path.Combine(temp.Path, "main.zasm");
    File.WriteAllText(source, text);

    using var shell = Create(name);
    await shell.OpenWorkspaceFileAsync(source);
    shell.Editor.CaretColumn = 6;
    await ExecuteAsync(shell, shell.CmdRenameSymbol);

    Assert.IsFalse(shell.FindResults.CanApply);
    Assert.AreEqual(text, shell.Editor.Text);
  });

  /// <summary>Reviews cross-file edits, validates stale previews and preserves encoding and open-tab undo.</summary>
  /// <param name="stale">Whether the header changes before confirmation.</param>
  [TestMethod]
  [DataRow(false)]
  [DataRow(true)]
  public async Task RenameAsync(bool stale) =>
    await HeadlessTest.RunAsync(async () =>
  {
    using var temp = new TemporaryDirectory();
    var project = Path.Combine(temp.Path, "App.zproj");
    var source = Path.Combine(temp.Path, "main.zasm");
    var header = Path.Combine(temp.Path, "data.zh");

    File.WriteAllText(project, """<Project><Entry Path="main.zasm"/></Project>""");
    File.WriteAllText(source, "push msg");
    File.WriteAllText(header, "msg db 'msg', 0", Encoding.UTF8);

    using var shell = Create("message");
    await shell.OpenWorkspaceFileAsync(project);
    await shell.OpenWorkspaceFileAsync(source);

    shell.Editor.Text = "push msg\nmov eax, MSG ; msg";
    shell.Editor.CaretColumn = 6;
    await ExecuteAsync(shell, shell.CmdRenameSymbol);

    Assert.IsTrue(shell.FindResults.CanApply, shell.Status);
    Assert.HasCount(3, shell.FindResults.Rows);
    Assert.AreEqual("msg db 'msg', 0", File.ReadAllText(header));

    if (stale)
      File.WriteAllText(header, "external");

    await ExecuteAsync(shell, shell.FindResults.CmdApply);
    Assert.AreEqual("push msg", File.ReadAllText(source));

    if (stale)
    {
      Assert.AreEqual("external", File.ReadAllText(header));
      Assert.AreEqual("push msg\nmov eax, MSG ; msg", shell.Editor.Text);
      return;
    }

    Assert.AreEqual("message db 'msg', 0", File.ReadAllText(header), shell.FindResults.Summary);
    Assert.IsTrue(File.ReadAllBytes(header).AsSpan().StartsWith(Encoding.UTF8.Preamble));
    Assert.AreEqual("push message\nmov eax, message ; msg", shell.Editor.Text);

    shell.Editor.Document.UndoStack.Undo();
    Assert.AreEqual("push msg\nmov eax, MSG ; msg", shell.Editor.Text);
  });

  /// <summary>Creates a workbench with real file access and a scripted rename prompt.</summary>
  /// <param name="name">Proposed name or null to cancel.</param>
  private static MainWindowViewModel Create(string? name = null)
  {
    var dialogs = new Mock<IEditorDialogService>();
    dialogs.Setup(d => d.GetLocalFileAsync(It.IsAny<string>())).ReturnsAsync((string path) => LocalTestFile.Create(path).Object);
    dialogs.Setup(d => d.RenameSymbolAsync(It.IsAny<string>())).ReturnsAsync(name);
    return new MainWindowViewModel(new EditorViewModel(), dialogs.Object);
  }

  /// <summary>Waits for the command to return control to the editor.</summary>
  /// <param name="shell">Workbench receiving the command.</param>
  /// <param name="command">Command to dispatch.</param>
  private static async Task ExecuteAsync(MainWindowViewModel shell, DelegateCommand command)
  {
    Assert.IsTrue(command.CanExecute());
    command.Execute();
    await WaitAsync(shell);
  }

  /// <summary>Waits for indexing and editor navigation to finish.</summary>
  /// <param name="shell">Workbench performing the operation.</param>
  private static async Task WaitAsync(MainWindowViewModel shell)
  {
    for (var i = 0; i < 500 && shell.IsBusy; i++)
      await Task.Delay(10);

    Assert.IsFalse(shell.IsBusy, shell.Status);
  }
}
