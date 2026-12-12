// Copyright Xeno Innovations, Inc. 2026
// See the LICENSE file in the project root for more information.

using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Input.Raw;
using Avalonia.Styling;
using Avalonia.Threading;
using AvaloniaEdit;
using AvaloniaEdit.Document;
using AvaloniaEdit.Highlighting;
using AvaloniaEdit.Rendering;
using Zero.Assembly;
using Zero.Compilation;
using Zero.Ide.Addins;
using Zero.Ide.Addins.ZeroCompiler;
using Zero.Ide.Docking;
using Zero.Ide.Highlighting;
using Zero.Ide.IntelliSense;
using Zero.Ide.ViewModels;
using Zero.Ide.Views;

namespace Zero.Ide.Tests;

[TestClass]
public class ZasmIntelliSenseTests
{
  private static readonly ZasmHighlighting Bundle = new();

  [TestMethod]
  [DataRow("  |", "")]
  [DataRow(" .entry: m|Ov eax, 42", "mOv")]
  [DataRow(" message d|b 'MOV; /*', 0", "db")]
  [DataRow("/* opening\nret\n*/ n|op", "nop")]
  [DataRow("mov|: ret", null)]
  [DataRow("call mo|v", null)]
  [DataRow("  mov|_symbol", null)]
  [DataRow("#target |linux-x64", null)]
  [DataRow("db 'mo|v'", null)]
  [DataRow("; mo|v", null)]
  [DataRow("// |", null)]
  [DataRow("/* opening\nmo|v", null)]
  [DataRow("/* opening\n|", null)]
  [DataRow("/*/|", null)]
  [DataRow("/**/|", "")]
  public void FindsOnlyTheStatementMnemonic(string source, string? expected)
  {
    var offset = source.IndexOf('|', StringComparison.Ordinal);
    var document = new TextDocument(source.Remove(offset, 1));
    using var highlighter = new DocumentHighlighter(document, EditorHighlighting.GetDefinition(Bundle, false)!);
    var line = document.GetLineByOffset(offset);
    var query = EditorIntelliSense.ReadQuery(document, line, highlighter, offset);
    var completions = new ZasmIntelliSenseProvider().GetCompletions(query);
    Assert.AreEqual(expected, completions is null ? null : query.Line.Substring(completions.Range.Start, completions.Range.Length));
  }

  [TestMethod]
  public async Task DockEditorUsesTheAddinSyntaxBundleForZasmAndHeadersAsync()
  {
    await HeadlessTest.RunAsync(() =>
    {
      var model = new EditorViewModel();
      using var document = new EditorDocument(model);
      model.Load("mov eax, 42", "example.ZASM");
      using var addins = new AddinFixture();
      var view = (EditorView)new DockViewLocator(addins.Host).Build(document)!;
      var window = new Window { Content = view, RequestedThemeVariant = ThemeVariant.Light };
      try
      {
        window.Show();
        Dispatcher.UIThread.RunJobs();

        var light = view.Editor.SyntaxHighlighting;
        Assert.IsNotNull(light);
        window.RequestedThemeVariant = ThemeVariant.Dark;
        Dispatcher.UIThread.RunJobs();
        var dark = view.Editor.SyntaxHighlighting;
        Assert.IsNotNull(dark);
        Assert.AreNotSame(light, dark);

        model.Rename("example.ZH");
        Assert.AreSame(dark, view.Editor.SyntaxHighlighting);

        model.Rename("example.txt");
        Assert.IsNull(view.Editor.SyntaxHighlighting);

        model.Rename("example.zasm");
        Assert.AreSame(dark, view.Editor.SyntaxHighlighting);
      }
      finally
      {
        window.Close();
      }
    });
  }

  [TestMethod]
  [DataRow("hover.zasm")]
  [DataRow("hover.zh")]
  public async Task HoverShowsInstructionDetailsAndSkipsOperandsAsync(string fileName)
  {
    await HeadlessTest.RunAsync(() =>
    {
      var model = new EditorViewModel();
      using var document = new EditorDocument(model);
      model.Load(".entry: MOV eax, 42\ncall mov", fileName);
      using var addins = new AddinFixture();
      var view = (EditorView)new DockViewLocator(addins.Host).Build(document)!;
      var window = new Window { Content = view, Width = 700, Height = 400 };
      try
      {
        window.Show();
        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();

        var textView = view.Editor.TextArea.TextView;
        var pointer = new Pointer(1, PointerType.Mouse, true);
        var position = textView.GetVisualPosition(new TextViewPosition(1, 10), VisualYPosition.LineMiddle);
        textView.RaiseEvent(new PointerEventArgs(TextView.PointerHoverEvent, textView, pointer, textView,
          position, 0, new PointerPointProperties(), KeyModifiers.None));

        Assert.IsTrue(ToolTip.GetIsOpen(textView));
        var details = (StackPanel)ToolTip.GetTip(textView)!;
        var text = string.Join("\n", details.Children.OfType<TextBlock>().Select(block => block.Text));
        StringAssert.Contains(text, "MOV · Data movement");
        StringAssert.Contains(text, "Windows x86");
        StringAssert.Contains(text, "Linux x64");
        StringAssert.Contains(text, "mov eax, 42");

        textView.RaiseEvent(new PointerEventArgs(TextView.PointerHoverStoppedEvent, textView, pointer, textView,
          position, 0, new PointerPointProperties(), KeyModifiers.None));
        Assert.IsFalse(ToolTip.GetIsOpen(textView));

        var operand = textView.GetVisualPosition(new TextViewPosition(2, 7), VisualYPosition.LineMiddle);
        textView.RaiseEvent(new PointerEventArgs(TextView.PointerHoverEvent, textView, pointer, textView,
          operand, 0, new PointerPointProperties(), KeyModifiers.None));
        Assert.IsNull(ToolTip.GetTip(textView));
      }
      finally
      {
        window.Close();
      }
    });
  }

  [TestMethod]
  [DataRow(".ZASM")]
  [DataRow(".ZH")]
  public async Task CompletingInTheMiddleOfAnInstructionPreservesOperandsAsync(string extension)
  {
    await HeadlessTest.RunAsync(() =>
    {
      var model = new EditorViewModel();
      using var document = new EditorDocument(model);
      model.Load(".entry: mOV eax, 42", "Example" + extension);
      using var addins = new AddinFixture();
      var view = (EditorView)new DockViewLocator(addins.Host).Build(document)!;
      var window = new Window { Content = view, Width = 700, Height = 400 };
      try
      {
        window.Show();
        view.Editor.TextArea.Focus();
        Dispatcher.UIThread.RunJobs();
        view.Editor.CaretOffset = ".entry: m".Length;

        window.KeyPressQwerty(PhysicalKey.Space, RawInputModifiers.Control);
        Dispatcher.UIThread.RunJobs();
        window.KeyPressQwerty(PhysicalKey.Tab, RawInputModifiers.None);

        Assert.AreEqual(".entry: mov eax, 42", model.Text);
        model.Document.UndoStack.Undo();
        Assert.AreEqual(".entry: mOV eax, 42", model.Text);

        model.Load("  ", "auto" + extension);
        view.Editor.CaretOffset = 2;
        window.KeyTextInput("mo");
        Dispatcher.UIThread.RunJobs();
        window.KeyPressQwerty(PhysicalKey.Tab, RawInputModifiers.None);
        Assert.AreEqual("  mov", model.Text);

        model.Load("mo", "plain.txt");
        view.Editor.CaretOffset = 2;
        window.KeyPressQwerty(PhysicalKey.Space, RawInputModifiers.Control);
        window.KeyPressQwerty(PhysicalKey.Tab, RawInputModifiers.None);
        StringAssert.StartsWith(model.Text, "mo");
        Assert.IsFalse(model.Text.StartsWith("mov", StringComparison.Ordinal));
      }
      finally
      {
        window.Close();
      }
    });
  }

  [TestMethod]
  public void DocumentedExamplesAssembleOnTheirListedTargets()
  {
    foreach (var instruction in ZasmInstructions.All)
    {
      if (instruction.WindowsOperands is not null)
        AssembleExample(instruction.Example, CompilationTarget.WindowsX86);

      AssembleExample(instruction.LinuxExample ?? instruction.Example, CompilationTarget.LinuxX64);
    }

    static void AssembleExample(string example, CompilationTarget target)
    {
      string[] program = [example, ".done: nop", ".loop: nop", "print_message: ret"];
      if (!example.Contains("message db", StringComparison.Ordinal))
        program = [.. program, "message db 'Hello', 0"];

      Assert.IsNotNull(new Assembler(target).Assemble(program), $"'{example}' for {target}");
    }
  }

  private sealed class AddinFixture : IDisposable
  {
    private readonly DirectoryInfo _directory = Directory.CreateTempSubdirectory("zero-intellisense-addin-");

    public AddinFixture() =>
      Host.Discover(Path.Combine(_directory.FullName, "registry"), AppContext.BaseDirectory, Path.Combine(_directory.FullName, "addins"));

    public AddinHost Host { get; } = new();

    public void Dispose()
    {
      Host.Dispose();
      _directory.Delete(recursive: true);
    }
  }
}
