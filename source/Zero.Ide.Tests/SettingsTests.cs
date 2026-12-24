// Copyright Xeno Innovations, Inc. 2026
// See the LICENSE file in the project root for more information.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Moq;
using Prism.Container.DryIoc;
using Prism.Dialogs;
using Prism.Ioc;
using Zero.Ide.Addins;
using Zero.Ide.Addins.ZeroCompiler;
using Zero.Ide.Controls;
using Zero.Ide.Extensibility;
using Zero.Ide.Models;
using Zero.Ide.Services;
using Zero.Ide.Themes;
using Zero.Ide.ViewModels;
using Zero.Ide.ViewModels.Options;
using Zero.Ide.Views;
using Zero.Ide.Views.Options;

namespace Zero.Ide.Tests;

[TestClass]
public class SettingsTests
{
  private string _directory = string.Empty;
  private string _filePath = string.Empty;

  [TestMethod]
  public void ApplyUpdatesEditorAndPersistsWithoutClosing()
  {
    var service = new IniSettingsService(_filePath);
    var editor = new EditorViewModel(service);

    editor.Document.Insert(0, "mov eax, 1");

    var options = new OptionsDialogViewModel(service);
    var closed = false;
    var changed = false;

    DialogUtilities.InitializeListener(options, (IDialogResult _) => closed = true);
    editor.PropertyChanged += (_, e) => changed |= e.PropertyName == nameof(EditorViewModel.Settings);
    options.OnDialogOpened(new DialogParameters());
    Assert.AreEqual("Environment", options.Categories[0].Title);
    Assert.AreEqual("General", options.PageTitle);
    Assert.AreSame(options.General, options.SelectedCategory?.Page);
    Assert.IsTrue(options.General.CheckForUpdatesOnStartup);
    Assert.IsFalse(options.General.IncludePrereleaseUpdates);
    options.General.CheckForUpdatesOnStartup = false;
    options.General.IncludePrereleaseUpdates = true;
    options.Editor.Appearance.FontSize = 18;
    options.Editor.Appearance.WordWrap = true;
    options.Editor.CodeCleanup.TrimTrailingWhitespaceOnSave = true;
    options.Editor.Appearance.SelectedTheme = options.Editor.Appearance.Themes.Single(t => t.Value == IdeTheme.CoolSlate);
    options.CmdApply.Execute();

    Assert.IsFalse(closed);
    Assert.IsTrue(changed);
    Assert.AreEqual(18, editor.Settings.FontSize);
    Assert.IsTrue(editor.Settings.WordWrap);
    Assert.IsTrue(editor.Settings.TrimTrailingWhitespaceOnSave);
    Assert.AreEqual(IdeTheme.CoolSlate, editor.Settings.Theme);
    Assert.IsFalse(service.Ide.CheckForUpdatesOnStartup);
    Assert.IsTrue(service.Ide.IncludePrereleaseUpdates);
    Assert.AreEqual(service.Ide, new IniSettingsService(_filePath).Ide);
    Assert.AreEqual("mov eax, 1", editor.Text);
    Assert.IsTrue(editor.Document.UndoStack.CanUndo);
  }

  [TestMethod]
  public void CancelDiscardsPendingEdits()
  {
    var service = new IniSettingsService(_filePath);
    var options = new OptionsDialogViewModel(service, AddinHost.Default);
    IDialogResult? result = null;
    DialogUtilities.InitializeListener(options, (IDialogResult value) => result = value);

    options.OnDialogOpened(new DialogParameters());
    options.Editor.Appearance.FontSize = 20;
    CompilerField(options).Value = "not saved";
    options.Editor.CodeCleanup.TrimTrailingWhitespaceOnSave = true;
    options.Editor.Appearance.SelectedTheme = options.Editor.Appearance.Themes.Single(t => t.Value == IdeTheme.Dark);
    options.CmdCancel.Execute();

    Assert.AreEqual(ButtonResult.Cancel, result?.Result);
    Assert.AreEqual(IdeSettings.Default, service.Ide);
    Assert.IsFalse(File.Exists(_filePath));
  }

  [TestCleanup]
  public void Cleanup()
  {
    var fixtureRoot = Path.GetFullPath(Path.Combine(Path.GetTempPath(), "Zero.Ide.Settings.Tests")) + Path.DirectorySeparatorChar;
    var directory = Path.GetFullPath(_directory);

    Assert.IsTrue(directory.StartsWith(fixtureRoot, StringComparison.OrdinalIgnoreCase));

    if (Directory.Exists(directory))
      Directory.Delete(directory, true);
  }

  [TestMethod]
  [DataRow("true", true)]
  [DataRow("FALSE", false)]
  [DataRow("invalid", false)]
  public void CleanupPreferenceLoadsAndOptionsReflectIt(string value, bool expected)
  {
    File.WriteAllText(_filePath, $"[CodeCleanup]\nTrimTrailingWhitespaceOnSave={value}\n");
    var settings = new IniSettingsService(_filePath);
    var options = new OptionsDialogViewModel(settings);
    options.OnDialogOpened(new DialogParameters());
    options.SelectedCategory = options.Categories.Single(c => c.Key == "editor").Children.Single(c => c.Key == "cleanup");
    Assert.AreSame(options.Editor.CodeCleanup, options.SelectedCategory?.Page);
    Assert.AreEqual("Code Cleanup", options.PageTitle);
    Assert.AreEqual(expected, options.Editor.CodeCleanup.TrimTrailingWhitespaceOnSave);
  }

  /// <summary>Checks legacy path loading, validation, Apply and explicit clearing through the add-in page.</summary>
  [TestMethod]
  public void CompilerOptionsMigrateOnApply()
  {
    var path = Path.Combine(_directory, "Zero CLI.exe");
    File.WriteAllText(path, string.Empty);
    File.WriteAllText(_filePath, $"[Compiler]\nPath={path}\n");
    var service = new IniSettingsService(_filePath);

    Assert.DoesNotContain(c => c.Title == "Languages", new OptionsDialogViewModel(service).Categories);

    var options = new OptionsDialogViewModel(service, AddinHost.Default);
    options.OnDialogOpened(new DialogParameters());
    var field = CompilerField(options);

    Assert.IsTrue(field.CanBrowse);
    Assert.IsNotNull(field.Definition.FilePatterns);
    Assert.AreEqual(path, field.Value);

    field.Value = "missing";
    options.CmdApply.Execute();

    Assert.AreEqual("Zero Compiler", options.PageTitle);
    Assert.IsFalse(string.IsNullOrEmpty(options.ErrorMessage));
    Assert.DoesNotContain("[Addin.Compiler]", File.ReadAllText(_filePath));

    field.Value = path;
    options.CmdApply.Execute();
    Assert.AreEqual(string.Empty, options.ErrorMessage);
    Assert.Contains("[Addin.Compiler]", File.ReadAllText(_filePath));

    field.Value = string.Empty;
    options.CmdApply.Execute();
    Assert.AreEqual(string.Empty, new IniSettingsService(_filePath).ReadAddinOptions("Compiler")["Path"]);
  }

  [TestMethod]
  public void ContainerInjectsSharedSettingsIntoEditor()
  {
    var service = new IniSettingsService(_filePath);
    var container = new DryIocContainerExtension();

    container.RegisterInstance<ISettingsService>(service);
    container.RegisterSingleton<EditorViewModel>();

    var editor = container.Resolve<EditorViewModel>();
    service.Save(IdeSettings.Default with { FontSize = 18 });

    Assert.AreSame(service.Ide, editor.Settings);
  }

  [TestMethod]
  public void FailedMenuThemeSaveKeepsPreviousSelectionAndReportsError()
  {
    var service = new Mock<ISettingsService>();
    service.SetupGet(s => s.Ide).Returns(IdeSettings.Default);
    service.Setup(s => s.Save(It.IsAny<IdeSettings>())).Throws(new IOException("Disk full"));

    var dialogs = new Mock<IEditorDialogService>();
    dialogs.Setup(d => d.ShowMessageAsync(It.IsAny<string>(), It.IsAny<string>())).Returns(Task.CompletedTask);

    var main = new MainWindowViewModel(new EditorViewModel(), dialogs.Object, service.Object);
    main.CmdThemeDark.Execute();

    Assert.IsTrue(main.IsSystemTheme);
    Assert.IsFalse(main.IsDarkTheme);

    dialogs.Verify(d => d.ShowMessageAsync("Operation failed", "Disk full"), Times.Once);
  }

  [TestMethod]
  public async Task GitTrackChangesOptionPersistsAndUpdatesAnOpenEditorAsync()
  {
    using var addins = new AddinHost();
    addins.Discover(Path.Combine(_directory, "registry"), AppContext.BaseDirectory, Path.Combine(_directory, "packages"));
    await HeadlessTest.RunAsync(() =>
    {
      var service = new IniSettingsService(_filePath);
      using var editor = new EditorViewModel(service);
      var editorView = new EditorView(addins) { DataContext = editor };
      var margin = editorView.Editor.TextArea.LeftMargins.OfType<ChangeMargin>().Single();

      var options = new OptionsDialogViewModel(service, addins);
      options.OnDialogOpened(new DialogParameters());

      var category = options.Categories.Single(c => c.Title == "Text Editor");
      options.SelectedCategory = category.Children.Single(c => c.Key == "git-change-tracking");

      var optionsView = new OptionsDialogView { DataContext = options };
      var window = new Window { Content = new StackPanel { Children = { editorView, optionsView } }, Width = 850, Height = 720 };

      try
      {
        window.Show();
        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();

        var checkbox = optionsView.GetVisualDescendants().OfType<CheckBox>().Single(box => box.Content is "Track Changes");
        Assert.IsTrue(checkbox.IsChecked);
        Assert.IsTrue(margin.IsVisible);

        checkbox.IsChecked = false;
        Assert.IsTrue(margin.IsVisible);
        options.CmdApply.Execute();
        Assert.IsFalse(margin.IsVisible);
        Assert.AreEqual("false", new IniSettingsService(_filePath).ReadAddinOptions("git-change-tracking")["TrackChanges"]);

        checkbox.IsChecked = true;
        options.CmdApply.Execute();
        Assert.IsTrue(margin.IsVisible);
      }
      finally
      {
        window.Close();
      }
    });
  }

  [TestMethod]
  public void IniRoundTripPreservesPathsAndEditorSettings()
  {
    var compiler = Path.Combine(_directory, "Zero compiler;#=test.exe");
    File.WriteAllText(compiler, "test executable");

    var expected = new IdeSettings
    {
      FontFamily = "Consolas, monospace",
      FontSize = 15.5,
      IndentationSize = 4,
      ConvertTabsToSpaces = false,
      ShowLineNumbers = false,
      WordWrap = true,
      Theme = IdeTheme.CoolSlate,
      TrimTrailingWhitespaceOnSave = true,
    };

    var service = new IniSettingsService(_filePath);
    var notifications = 0;
    service.SettingsChanged += (_, _) => notifications++;
    service.Save(expected, new Dictionary<string, IReadOnlyDictionary<string, string>>
    {
      ["Compiler"] = new Dictionary<string, string> { ["Path"] = compiler },
    });
    Assert.AreEqual(compiler, new IniSettingsService(_filePath).ReadAddinOptions("Compiler")["Path"]);

    Assert.AreEqual(expected, new IniSettingsService(_filePath).Ide);
    Assert.AreEqual(1, notifications);

    Assert.Contains("[Addin.Compiler]", File.ReadAllText(_filePath));
    Assert.Contains("[Editor]", File.ReadAllText(_filePath));
    Assert.IsEmpty(Directory.GetFiles(_directory, "*.tmp"));
  }

  [TestInitialize]
  public void Initialize()
  {
    _directory = Path.Combine(Path.GetTempPath(), "Zero.Ide.Settings.Tests", Guid.NewGuid().ToString("N"));
    Directory.CreateDirectory(_directory);
    _filePath = Path.Combine(_directory, "settings.ini");
  }

  [TestMethod]
  public void InstalledLayoutFindsCompilerWithoutPathEnvironment()
  {
    var root = Path.Combine(_directory, "installed");
    var ide = Path.Combine(root, "ide");
    var bin = Directory.CreateDirectory(Path.Combine(root, "bin"));

    Directory.CreateDirectory(ide);

    var compiler = Path.Combine(bin.FullName, OperatingSystem.IsWindows() ? "zero.exe" : "zero");
    Assert.AreEqual(string.Empty, ZeroCompilerOptions.FindInstalledCompiler(ide));

    File.WriteAllText(compiler, string.Empty);
    Assert.AreEqual(compiler, ZeroCompilerOptions.FindInstalledCompiler(ide));
  }

  [TestMethod]
  public void InvalidSettingsDoNotOverwriteFileOrPublishChanges()
  {
    var service = new IniSettingsService(_filePath);
    service.Save(IdeSettings.Default);

    var original = File.ReadAllText(_filePath);
    var notifications = 0;
    service.SettingsChanged += (_, _) => notifications++;

    Assert.ThrowsExactly<ArgumentException>(() => service.Save(service.Ide with { FontSize = 100 }));
    Assert.AreEqual(original, File.ReadAllText(_filePath));
    Assert.AreEqual(IdeSettings.Default, service.Ide);
    Assert.AreEqual(0, notifications);
  }

  /// <summary>Checks that language add-ins share one parent and remain selectable by settings key.</summary>
  [TestMethod]
  public void LanguageAddinsShareCategory()
  {
    var options = new OptionsDialogViewModel(new IniSettingsService(_filePath), AddinHost.Default);
    options.OnDialogOpened(new DialogParameters { { OptionsDialogViewModel.CategoryKeyParameter, "NSIS" } });

    var parent = options.Categories.Single(c => c.Title == "Languages");
    Assert.AreEqual(ToolsOptionsCategory.Languages, parent.Key);
    Assert.AreSequenceEqual(
      ["Environment", "Text Editor", "Languages", "Version Control"],
      [.. options.Categories.Select(c => c.Title)]);

    Assert.HasCount(2, parent.Children);
    Assert.AreEqual("Zero Compiler", parent.Children[0].Title);
    Assert.AreEqual("NSIS", parent.Children[1].Title);
    Assert.AreSame(parent.Children[1], options.SelectedCategory);
    Assert.AreSame(parent.Children, ((OptionsOverviewViewModel)parent.Page).Sections);
    Assert.DoesNotContain(c => c.Key is "Compiler" or "NSIS", options.Categories);

    options.OnDialogOpened(new DialogParameters { { OptionsDialogViewModel.CategoryKeyParameter, "Compilers" } });
    Assert.AreSame(parent, options.SelectedCategory);
  }

  [TestMethod]
  public void MalformedValuesFallBackIndividuallyAndKeysIgnoreCase()
  {
    File.WriteAllText(_filePath, """
      ; hand-edited preferences
      [eDiToR]
      FontSize=NaN
      IndentationSize=999
      FontFamily=""
      ShowLineNumbers=invalid
      ConvertTabsToSpaces=false
      WordWrap=TRUE
      malformed line
      """);

    var actual = new IniSettingsService(_filePath).Ide;

    Assert.AreEqual(12, actual.FontSize);
    Assert.AreEqual(2, actual.IndentationSize);
    Assert.AreEqual(IdeSettings.Default.FontFamily, actual.FontFamily);
    Assert.IsTrue(actual.ShowLineNumbers);
    Assert.IsFalse(actual.ConvertTabsToSpaces);
    Assert.IsTrue(actual.WordWrap);
  }

  [TestMethod]
  public void MenuThemeChangesPreserveEditorSettingsAndTrackOptionsChanges()
  {
    var service = new IniSettingsService(_filePath);
    service.Save(service.Ide with { FontSize = 19, WordWrap = true });
    var main = new MainWindowViewModel(new EditorViewModel(service), Mock.Of<IEditorDialogService>(), service);

    Assert.IsTrue(main.IsSystemTheme);

    main.CmdThemeCoolSlate.Execute();

    Assert.IsTrue(main.IsCoolSlateTheme);
    Assert.IsFalse(main.IsSystemTheme);
    Assert.AreEqual(19, service.Ide.FontSize);
    Assert.IsTrue(service.Ide.WordWrap);

    var notifications = 0;
    main.PropertyChanged += (_, e) => { if (e.PropertyName == nameof(main.IsLightTheme)) notifications++; };
    var options = new OptionsDialogViewModel(service);
    options.OnDialogOpened(new DialogParameters());
    Assert.AreEqual(IdeTheme.CoolSlate, options.Editor.Appearance.SelectedTheme.Value);

    options.Editor.Appearance.SelectedTheme = options.Editor.Appearance.Themes.Single(t => t.Value == IdeTheme.Light);
    options.CmdApply.Execute();
    Assert.IsTrue(main.IsLightTheme);
    Assert.IsFalse(main.IsCoolSlateTheme);
    Assert.AreEqual(1, notifications);

    main.CmdThemeDark.Execute();
    Assert.IsTrue(main.IsDarkTheme);

    main.CmdThemeSystem.Execute();
    Assert.IsTrue(main.IsSystemTheme);
    Assert.AreEqual(IdeTheme.System, new IniSettingsService(_filePath).Ide.Theme);
  }

  [TestMethod]
  public void MissingFileUsesDefaultsWithoutCreatingFile()
  {
    var service = new IniSettingsService(_filePath);
    Assert.AreEqual(IdeSettings.Default, service.Ide);
    Assert.IsFalse(File.Exists(_filePath));
  }

  [TestMethod]
  public void OkDoesNotCloseWhenSaveFails()
  {
    var service = new Mock<ISettingsService>();
    service.SetupGet(s => s.Ide).Returns(IdeSettings.Default);
    service.SetupGet(s => s.FilePath).Returns(_filePath);
    service.Setup(s => s.Save(It.IsAny<IdeSettings>())).Throws(new IOException("Disk full"));

    var options = new OptionsDialogViewModel(service.Object);
    var closed = false;

    DialogUtilities.InitializeListener(options, (IDialogResult _) => closed = true);
    options.OnDialogOpened(new DialogParameters());
    options.CmdOk.Execute();

    Assert.IsFalse(closed);
    Assert.AreEqual("Disk full", options.ErrorMessage);
  }

  [TestMethod]
  public void OkSavesAndCloses()
  {
    var service = new IniSettingsService(_filePath);
    var options = new OptionsDialogViewModel(service);

    IDialogResult? result = null;
    DialogUtilities.InitializeListener(options, (IDialogResult value) => result = value);

    options.OnDialogOpened(new DialogParameters());
    options.Editor.Indentation.IndentationSize = 4;
    options.CmdOk.Execute();

    Assert.AreEqual(ButtonResult.OK, result?.Result);
    Assert.AreEqual(4, new IniSettingsService(_filePath).Ide.IndentationSize);
  }

  [TestMethod]
  [DoNotParallelize]
  public async Task PomodoroResetRestoresOnlyDraftDurationsUntilApplyAsync() => await HeadlessTest.RunAsync(() =>
      {
        var service = new IniSettingsService(_filePath);
        var options = new OptionsDialogViewModel(service, AddinHost.Default);
        options.OnDialogOpened(new DialogParameters { { OptionsDialogViewModel.CategoryKeyParameter, "Pomodoro" } });
        var page = (AddinOptionsViewModel)options.SelectedCategory!.Page;
        page.Fields[0].Value = "40";
        page.Fields[1].Value = "8";
        page.Fields[2].Value = "20";
        options.CmdApply.Execute();

        var view = new OptionsDialogView { DataContext = options };
        var window = new Window { Content = view, Width = 820, Height = 570 };
        try
        {
          window.Show();
          Dispatcher.UIThread.RunJobs();
          window.UpdateLayout();
          var labels = view.GetVisualDescendants().OfType<TextBlock>().Where(t => t.IsEffectivelyVisible);

          Assert.Contains(t => t.Text?.Contains("Pomodoro Technique") == true, labels);
          Assert.Contains(t => t.Text == "Recommended Pomodoro timer settings", labels);

          var reset = view.GetVisualDescendants().OfType<Button>().Single(b => b.IsEffectivelyVisible && Equals(b.Content, "Reset"));
          reset.Command!.Execute(null);
          Dispatcher.UIThread.RunJobs();

          Assert.AreSequenceEqual(["25", "5", "15"],
            [.. view.GetVisualDescendants().OfType<TextBox>().Where(t => t.IsEffectivelyVisible).Select(t => t.Text!)]);

          Assert.AreEqual("40", service.ReadAddinOptions("Pomodoro")["Focus"]);

          options.CmdApply.Execute();
          var saved = new IniSettingsService(_filePath).ReadAddinOptions("Pomodoro");
          Assert.AreSequenceEqual(["25", "5", "15"], [.. page.Fields.Select(f => saved[f.Definition.Key])]);
        }
        finally
        {
          window.Close();
        }
      });

  [TestMethod]
  public void SaveFailureLeavesCurrentSettingsUnchanged()
  {
    var blocker = Path.Combine(_directory, "blocker");
    File.WriteAllText(blocker, "not a directory");
    var service = new IniSettingsService(Path.Combine(blocker, "settings.ini"));

    Assert.ThrowsExactly<IOException>(() => service.Save(IdeSettings.Default with { FontSize = 18 }));
    Assert.AreEqual(IdeSettings.Default, service.Ide);
  }

  [TestMethod]
  public void SavePreservesUnknownSectionsAndEscapedValues()
  {
    File.WriteAllText(_filePath, "[Future]\nValue=\"a \"\"quote\"\"; # = value\"\n[Editor]\nFutureOption=enabled\n");
    var service = new IniSettingsService(_filePath);
    service.Save(service.Ide with { FontSize = 18 });
    var contents = File.ReadAllText(_filePath);

    Assert.Contains("[Future]", contents);
    Assert.Contains("Value=\"a \"\"quote\"\"; # = value\"", contents);
    Assert.Contains("FutureOption=\"enabled\"", contents);
  }

  [TestMethod]
  public void StandardOptionsCategoriesResolveKeysAndTitles()
  {
    Assert.AreSequenceEqual(
      ["Environment", "Projects", "Text Editor", "Languages", "Debugging", "Version Control", "Other"],
      ToolsOptionsCategory.Standard.Select(c => c.Title).ToArray());

    foreach (var (key, title) in ToolsOptionsCategory.Standard)
    {
      Assert.AreEqual(key, ToolsOptionsCategory.ResolveKey(key));
      Assert.AreEqual(key, ToolsOptionsCategory.ResolveKey(title));
    }

    Assert.AreEqual(ToolsOptionsCategory.Languages, ToolsOptionsCategory.ResolveKey(" compilers "));
    Assert.AreEqual("Custom Group", ToolsOptionsCategory.ResolveKey("Custom Group"));
    Assert.AreEqual(string.Empty, ToolsOptionsCategory.ResolveKey(null));
  }

  [TestMethod]
  [DoNotParallelize]
  public async Task SwitchingRenderedPagesPreservesDraftsUntilApplyAsync()
  {
    await HeadlessTest.RunAsync(() =>
    {
      var service = new IniSettingsService(_filePath);
      var options = new OptionsDialogViewModel(service, AddinHost.Default);
      options.OnDialogOpened(new DialogParameters());

      var view = new OptionsDialogView { DataContext = options };
      var window = new Window { Content = view, Width = 820, Height = 570 };
      window.Show();

      try
      {
        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();
        var tree = view.GetVisualDescendants().OfType<TreeView>().Single();
        var general = view.GetVisualDescendants().OfType<GeneralOptionsView>().Single();
        general.GetVisualDescendants().OfType<CheckBox>().First().IsChecked = false;

        var languages = options.Categories.Single(c => c.Title == "Languages");
        tree.SelectedItem = languages;
        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();

        var languageOverview = VisibleOverview(view, languages);
        var paths = languageOverview.GetVisualDescendants().OfType<TextBox>().ToArray();

        Assert.HasCount(languages.Children.Count, paths);

        var executable = Path.Combine(_directory, "zero.exe");
        File.WriteAllText(executable, string.Empty);
        paths[0].Text = executable;
        paths[1].Text = _directory;

        tree.SelectedItem = languages.Children[0];
        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();
        var field = CompilerField(options);

        Assert.AreEqual(executable, view.GetVisualDescendants().OfType<TextBox>().Single(t => t.IsEffectivelyVisible).Text);
        Assert.Contains(b => b.DataContext == field && b.IsEffectivelyVisible, view.GetVisualDescendants().OfType<Button>());

        var editor = options.Categories.Single(c => c.Key == "editor");
        tree.SelectedItem = editor;
        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();

        var overview = VisibleOverview(view, editor);
        var cleanup = overview.GetVisualDescendants().OfType<CodeCleanupOptionsView>().Single();
        cleanup.GetVisualDescendants().OfType<CheckBox>().Single().IsChecked = true;

        tree.SelectedItem = editor.Children[2];
        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();

        Assert.IsTrue(
          view.GetVisualDescendants()
          .OfType<CodeCleanupOptionsView>()
          .Single(page => page.IsEffectivelyVisible)
          .GetVisualDescendants()
          .OfType<CheckBox>()
          .Single().IsChecked);

        Assert.IsFalse(File.Exists(_filePath));

        tree.SelectedItem = editor;
        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();

        Assert.AreSame(overview, VisibleOverview(view, editor));
        Assert.AreSame(cleanup, overview.GetVisualDescendants().OfType<CodeCleanupOptionsView>().Single());

        var environment = options.Categories.Single(c => c.Key == ToolsOptionsCategory.Environment);
        tree.SelectedItem = environment;
        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();

        var environmentOverview = VisibleOverview(view, environment);
        var overviewGeneral = environmentOverview.GetVisualDescendants().OfType<GeneralOptionsView>().Single();
        Assert.IsFalse(overviewGeneral.GetVisualDescendants().OfType<CheckBox>().First().IsChecked);

        tree.SelectedItem = environment.Children[0];
        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();
        Assert.AreSame(general, view.GetVisualDescendants().OfType<GeneralOptionsView>().Single(page => page.IsEffectivelyVisible));

        var apply = view.GetVisualDescendants().OfType<Button>().Single(button => button.Content is "Apply");
        apply.Command!.Execute(null);
        var persisted = new IniSettingsService(_filePath);
        Assert.AreEqual(executable, persisted.ReadAddinOptions("Compiler")["Path"]);
        Assert.AreEqual(_directory, persisted.ReadAddinOptions("NSIS")["Path"]);

        var saved = persisted.Ide;
        Assert.IsFalse(saved.CheckForUpdatesOnStartup);
        Assert.IsTrue(saved.TrimTrailingWhitespaceOnSave);
      }
      finally
      {
        window.Close();
      }
    });
  }

  [TestMethod]
  [DataRow("System", IdeTheme.System)]
  [DataRow("light", IdeTheme.Light)]
  [DataRow("DARK", IdeTheme.Dark)]
  [DataRow("CoolSlate", IdeTheme.CoolSlate)]
  [DataRow("unknown", IdeTheme.System)]
  [DataRow("99", IdeTheme.System)]
  public void ThemeLoadsAndRoundTripsWithSafeFallback(string value, IdeTheme expected)
  {
    File.WriteAllText(_filePath, $"[Appearance]\nTheme={value}\n");
    var service = new IniSettingsService(_filePath);

    Assert.AreEqual(expected, service.Ide.Theme);

    service.Save(service.Ide);
    Assert.AreEqual(expected, new IniSettingsService(_filePath).Ide.Theme);
  }

  [TestMethod]
  public void ThemeVariantsRetainSystemFollowingAndDarkSlateFallback()
  {
    Assert.AreSame(ThemeVariant.Default, IdeThemes.GetVariant(IdeTheme.System));
    Assert.AreSame(ThemeVariant.Light, IdeThemes.GetVariant(IdeTheme.Light));
    Assert.AreSame(ThemeVariant.Dark, IdeThemes.GetVariant(IdeTheme.Dark));
    Assert.AreSame(ThemeVariant.Dark, IdeThemes.CoolSlateVariant.InheritVariant);
    Assert.IsTrue(IdeThemes.IsDark(IdeThemes.GetVariant(IdeTheme.CoolSlate)));
    Assert.IsFalse(IdeThemes.IsDark(ThemeVariant.Light));
  }

  /// <summary>Gets the executable field contributed by the packaged ZeroCompiler add-in.</summary>
  /// <param name="options">Dialog containing discovered pages.</param>
  private static AddinOptionField CompilerField(OptionsDialogViewModel options) =>
    ((AddinOptionsViewModel)options.Categories.Single(c => c.Title == "Languages").Children.Single(c => c.Key == "Compiler").Page).Fields.Single();

  /// <summary>Checks the visible overview's bold, underlined section titles against the tree.</summary>
  /// <param name="view">Rendered Options dialog.</param>
  /// <param name="category">Selected parent category.</param>
  private static OptionsOverviewView VisibleOverview(OptionsDialogView view, OptionsCategory category)
  {
    var overview = view.GetVisualDescendants().OfType<OptionsOverviewView>().Single(page => page.IsEffectivelyVisible);
    var headings = overview.GetVisualDescendants().OfType<TextBlock>()
      .Where(t => t.FontWeight == FontWeight.Bold && t.TextDecorations?.Any(d => d.Location == TextDecorationLocation.Underline) == true)
      .Select(t => t.Text).ToArray();

    Assert.AreSequenceEqual(category.Children.Select(c => c.Title).ToArray(), headings);
    return overview;
  }
}
