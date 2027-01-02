// Copyright 2026-2027 Xeno Innovations, Inc.
// See the LICENSE file in the project root for more information.
// File: OptionsDialogViewModel.cs

using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Prism.Commands;
using Prism.Dialogs;
using Zero.Ide.Addins;
using Zero.Ide.Core.Services;
using Zero.Ide.Extensibility.Options;

namespace Zero.Ide.ViewModels.Options;

/// <summary>Owns the Options dialog's draft pages and saves their settings together.</summary>
public class OptionsDialogViewModel : ViewModelBase, IDialogAware
{
  internal const string CategoryKeyParameter = "category";
  private readonly Dictionary<string, AddinOptionsViewModel> _addinPages = new(StringComparer.OrdinalIgnoreCase);
  private readonly ISettingsService _settings;

  private string _errorMessage = string.Empty;
  private bool _isBrowsing;
  private OptionsCategory? _selectedCategory;
  private string _statusMessage = string.Empty;

  /// <summary>Creates the option pages and the dialog's shared save commands.</summary>
  /// <param name="settings">The persisted IDE settings service.</param>
  /// <param name="addins">The registry that supplies add-in pages.</param>
  public OptionsDialogViewModel(ISettingsService settings, AddinHost? addins = null)
  {
    _settings = settings;

    var sections = new Dictionary<string, List<OptionsCategory>>(StringComparer.OrdinalIgnoreCase)
    {
      [ToolsOptionsCategory.Environment] = [new("general", "General", General), new("keyboard", "Keyboard", Keyboard)],
      [ToolsOptionsCategory.TextEditor] =
      [
        new("appearance", "Appearance", Editor.Appearance),
        new("indentation", "Indentation", Editor.Indentation),
        new("cleanup", "Code Cleanup", Editor.CodeCleanup),
      ],
    };

    try
    {
      if (addins is not null)
      {
        var groups = new Dictionary<string, List<IOptionsPageProvider>>(StringComparer.OrdinalIgnoreCase);
        foreach (var provider in addins.GetOptionsPages())
        {
          var parent = ToolsOptionsCategory.ResolveKey(provider.ParentCategory);
          if (!groups.TryGetValue(parent, out var providers))
            groups.Add(parent, providers = []);

          providers.Add(provider);
        }

        foreach (var group in groups)
        {
          if (!sections.TryGetValue(group.Key, out var pages))
            sections.Add(group.Key, pages = []);

          if (group.Key.Length > 0)
            group.Value.Sort((a, b) => a.Order.CompareTo(b.Order));

          foreach (var provider in group.Value)
          {
            var page = new AddinOptionsViewModel(provider);
            if (_addinPages.TryAdd(provider.Key, page))
              pages.Add(new OptionsCategory(provider.Key, provider.Title, page));
          }
        }
      }
    }
    catch (Exception ex)
    {
      System.Diagnostics.Trace.TraceError($"Could not load add-in Options pages: {ex}");
    }

    Categories = CreateCategories(sections);
    SelectedCategory = Categories[0].Children[0];
    CmdApply = new DelegateCommand(() => Save(), CanCloseDialog).ObservesProperty(() => IsBrowsing);
    CmdCancel = new DelegateCommand(() => RequestClose.Invoke(ButtonResult.Cancel), CanCloseDialog).ObservesProperty(() => IsBrowsing);
    CmdOk = new DelegateCommand(() =>
    {
      if (Save())
        RequestClose.Invoke(ButtonResult.OK);
    }, CanCloseDialog).ObservesProperty(() => IsBrowsing);
  }

  /// <summary>Gets the root entries in the options tree.</summary>
  public IReadOnlyList<OptionsCategory> Categories { get; }

  /// <summary>Gets the command that saves settings and keeps the dialog open.</summary>
  public DelegateCommand CmdApply { get; }

  /// <summary>Gets the command that closes without applying pending edits.</summary>
  public DelegateCommand CmdCancel { get; }

  /// <summary>Gets the command that saves settings and closes on success.</summary>
  public DelegateCommand CmdOk { get; }

  /// <summary>Gets the editor preferences being edited.</summary>
  public EditorOptionsViewModel Editor { get; } = new();

  /// <summary>Gets the validation or save error shown in the dialog.</summary>
  public string ErrorMessage { get => _errorMessage; private set => SetProperty(ref _errorMessage, value); }

  /// <summary>Gets the general IDE settings being edited.</summary>
  public GeneralOptionsViewModel General { get; } = new();

  /// <summary>Gets whether a file or folder picker is open.</summary>
  public bool IsBrowsing { get => _isBrowsing; private set => SetProperty(ref _isBrowsing, value); }

  /// <summary>Gets the keyboard profile and shortcut assignments being edited.</summary>
  public KeyboardOptionsViewModel Keyboard { get; } = new();

  /// <summary>Gets the title of the selected options page.</summary>
  public string PageTitle => SelectedCategory?.Title ?? "Options";

  /// <summary>Gets the listener used to close the dialog with a result.</summary>
  public DialogCloseListener RequestClose { get; }

  /// <summary>Gets or sets the category displayed in the content pane.</summary>
  public OptionsCategory? SelectedCategory
  {
    get => _selectedCategory;
    set
    {
      if (SetProperty(ref _selectedCategory, value))
        RaisePropertyChanged(nameof(PageTitle));
    }
  }

  /// <summary>Gets the path of the IDE settings file.</summary>
  public string SettingsFilePath => _settings.FilePath;

  /// <summary>Gets the feedback shown after applying settings.</summary>
  public string StatusMessage { get => _statusMessage; private set => SetProperty(ref _statusMessage, value); }

  /// <summary>Checks whether Prism may close the dialog.</summary>
  /// <returns>True when no path picker is open.</returns>
  public bool CanCloseDialog() => !IsBrowsing;

  /// <summary>Completes the Prism dialog lifecycle without retaining resources.</summary>
  public void OnDialogClosed()
  {
  }

  /// <summary>Loads persisted preferences and selects the requested options category.</summary>
  /// <param name="parameters">The optional initial category and other dialog settings.</param>
  public void OnDialogOpened(IDialogParameters parameters)
  {
    var settings = _settings.Ide;
    Keyboard.Load(settings);
    General.CheckForUpdatesOnStartup = settings.CheckForUpdatesOnStartup;
    General.IncludePrereleaseUpdates = settings.IncludePrereleaseUpdates;

    Editor.Appearance.SelectTheme(settings.Theme);
    Editor.Appearance.FontFamily = settings.FontFamily;
    Editor.Appearance.FontSize = settings.FontSize;
    Editor.Appearance.ShowLineNumbers = settings.ShowLineNumbers;
    Editor.Appearance.WordWrap = settings.WordWrap;
    Editor.Indentation.IndentationSize = settings.IndentationSize;
    Editor.Indentation.ConvertTabsToSpaces = settings.ConvertTabsToSpaces;
    Editor.CodeCleanup.TrimTrailingWhitespaceOnSave = settings.TrimTrailingWhitespaceOnSave;

    foreach (var page in _addinPages)
      page.Value.Load(_settings.ReadAddinOptions(page.Key));

    SelectedCategory = Categories[0].Children[0];
    var categoryKey = parameters.GetValue<string>(CategoryKeyParameter);

    if (!string.IsNullOrWhiteSpace(categoryKey))
      SelectCategory(categoryKey);

    ErrorMessage = _settings.LoadError ?? string.Empty;
    StatusMessage = string.Empty;
  }

  /// <summary>Guards the dialog while a file or folder picker is open.</summary>
  /// <param name="field">Draft option that receives the chosen local path.</param>
  /// <param name="pick">Opens the picker and returns null on cancellation.</param>
  /// <returns>A task that completes when the path picker result has been handled.</returns>
  internal async Task BrowseAsync(AddinOptionField field, Func<Task<string?>> pick)
  {
    if (IsBrowsing)
      return;

    IsBrowsing = true;
    ErrorMessage = StatusMessage = string.Empty;
    try
    {
      if (await pick() is { } path)
        field.Value = path;
    }
    catch (Exception ex)
    {
      ErrorMessage = ex.Message;
    }
    finally
    {
      IsBrowsing = false;
    }
  }

  /// <summary>Lists populated standard categories first, followed by custom groups and standalone pages.</summary>
  /// <param name="sections">The option pages grouped by section name.</param>
  /// <returns>The category tree displayed by the options dialog.</returns>
  private static List<OptionsCategory> CreateCategories(Dictionary<string, List<OptionsCategory>> sections)
  {
    var categories = new List<OptionsCategory>();
    foreach (var (key, title) in ToolsOptionsCategory.Standard)
    {
      if (!sections.Remove(key, out var pages) || pages.Count == 0)
        continue;

      // Standard categories are always shown, even if they have no pages.
      categories.Add(OptionsCategory.Overview(key, title, pages));
    }

    // Remaining sections are custom groups or standalone pages, sorted by their key.
    foreach (var (key, pages) in sections)
    {
      if (key.Length == 0)
        categories.AddRange(pages);
      else if (pages.Count > 0)
        categories.Add(OptionsCategory.Overview(key, key, pages));
    }

    return categories;
  }

  /// <summary>Validates and persists all draft pages as a single settings update.</summary>
  /// <returns>Whether the settings service accepted the update.</returns>
  private bool Save()
  {
    ErrorMessage = string.Empty;
    StatusMessage = string.Empty;
    try
    {
      var addinOptions = new Dictionary<string, IReadOnlyDictionary<string, string>>();
      foreach (var page in _addinPages)
      {
        var values = page.Value.GetValues();
        if (page.Value.Validate(values) is { } error)
        {
          ErrorMessage = error;
          SelectCategory(page.Key);
          return false;
        }

        addinOptions.Add(page.Key, values);
      }

      var settings = _settings.Ide with
      {
        VisualStudioKeyboard = Keyboard.Profile == 1,
        ZeroShortcuts = Keyboard.Encode(0),
        VisualStudioShortcuts = Keyboard.Encode(1),
        CheckForUpdatesOnStartup = General.CheckForUpdatesOnStartup,
        IncludePrereleaseUpdates = General.IncludePrereleaseUpdates,
        Theme = Editor.Appearance.SelectedTheme.Value,
        FontFamily = Editor.Appearance.FontFamily.Trim(),
        FontSize = Editor.Appearance.FontSize,
        IndentationSize = Editor.Indentation.IndentationSize,
        ConvertTabsToSpaces = Editor.Indentation.ConvertTabsToSpaces,
        ShowLineNumbers = Editor.Appearance.ShowLineNumbers,
        WordWrap = Editor.Appearance.WordWrap,
        TrimTrailingWhitespaceOnSave = Editor.CodeCleanup.TrimTrailingWhitespaceOnSave,
      };

      if (addinOptions.Count > 0)
        _settings.Save(settings, addinOptions);
      else
        _settings.Save(settings);

      StatusMessage = "Settings saved.";
      return true;
    }
    catch (Exception ex)
    {
      ErrorMessage = ex.Message;
      return false;
    }
  }

  /// <summary>Selects a page by its stable settings key, including pages under shared categories.</summary>
  /// <param name="key">Key requested by a shortcut or a page reporting a validation error.</param>
  private void SelectCategory(string key)
  {
    var parentKey = ToolsOptionsCategory.ResolveKey(key);
    foreach (var category in Categories)
    {
      if (category.Key.Equals(parentKey, StringComparison.OrdinalIgnoreCase))
      {
        SelectedCategory = category;
        return;
      }

      foreach (var child in category.Children)
        if (child.Key.Equals(key, StringComparison.OrdinalIgnoreCase))
        {
          SelectedCategory = child;
          return;
        }
    }
  }
}
