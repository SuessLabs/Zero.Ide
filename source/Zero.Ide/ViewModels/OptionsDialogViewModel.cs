// Copyright Xeno Innovations, Inc. 2026
// See the LICENSE file in the project root for more information.

using System;
using System.Collections.Generic;
using System.ComponentModel;
using Prism.Commands;
using Prism.Dialogs;
using Zero.Ide.Addins;
using Zero.Ide.Services;
using Zero.Ide.ViewModels.Options;

namespace Zero.Ide.ViewModels;

/// <summary>Owns the Options dialog's draft pages and saves their settings together.</summary>
public class OptionsDialogViewModel : ViewModelBase, IDialogAware
{
  internal const string CategoryKeyParameter = "category";
  private readonly Dictionary<string, AddinOptionsViewModel> _addinPages = new(StringComparer.OrdinalIgnoreCase);
  private readonly ISettingsService _settings;
  private string _errorMessage = string.Empty;
  private OptionsCategory? _selectedCategory;
  private string _statusMessage = string.Empty;

  /// <summary>Creates the option pages and the dialog's shared save commands.</summary>
  /// <param name="settings">The persisted IDE settings service.</param>
  /// <param name="dialogs">The service used to browse for the compiler.</param>
  /// <param name="addins">The registry that supplies add-in pages.</param>
  public OptionsDialogViewModel(ISettingsService settings, IEditorDialogService dialogs, AddinHost? addins = null)
  {
    _settings = settings;
    Compiler = new CompilerOptionsViewModel(dialogs);
    Compiler.PropertyChanged += OnCompilerPropertyChanged;

    List<OptionsCategory> categories =
    [
      new("environment", "Environment", General) { Children = [new("general", "General", General)] },
      new("compiler", "Compiler", Compiler),
      new("editor", "Editor", Editor)
      {
        Children =
        [
          new("appearance", "Appearance", Editor.Appearance),
          new("indentation", "Indentation", Editor.Indentation),
          new("cleanup", "Code Cleanup", Editor.CodeCleanup),
        ],
      },
    ];

    try
    {
      if (addins is not null)
        foreach (var provider in addins.GetOptionsPages())
        {
          var page = new AddinOptionsViewModel(provider);
          if (_addinPages.TryAdd(provider.Key, page))
            categories.Add(new OptionsCategory(provider.Key, provider.Title, page));
        }
    }
    catch (Exception ex)
    {
      System.Diagnostics.Trace.TraceError($"Could not load add-in Options pages: {ex}");
    }

    Categories = categories;
    SelectedCategory = Categories[0].Children[0];
    CmdApply = new DelegateCommand(() => Save(), CanCloseDialog).ObservesProperty(() => IsBrowsing);
    CmdCancel = new DelegateCommand(() => RequestClose.Invoke(ButtonResult.Cancel), CanCloseDialog).ObservesProperty(() => IsBrowsing);
    CmdOk = new DelegateCommand(() =>
    {
      if (Save())
        RequestClose.Invoke(ButtonResult.OK);
    }, CanCloseDialog).ObservesProperty(() => IsBrowsing);
  }

  public IReadOnlyList<OptionsCategory> Categories { get; }
  public DelegateCommand CmdApply { get; }
  public DelegateCommand CmdCancel { get; }
  public DelegateCommand CmdOk { get; }
  public CompilerOptionsViewModel Compiler { get; }
  public EditorOptionsViewModel Editor { get; } = new();
  public string ErrorMessage { get => _errorMessage; private set => SetProperty(ref _errorMessage, value); }
  public GeneralOptionsViewModel General { get; } = new();
  public bool IsBrowsing => Compiler.IsBrowsing;
  public string PageTitle => SelectedCategory?.Title ?? "Options";
  public DialogCloseListener RequestClose { get; }

  public OptionsCategory? SelectedCategory
  {
    get => _selectedCategory;
    set
    {
      if (SetProperty(ref _selectedCategory, value))
        RaisePropertyChanged(nameof(PageTitle));
    }
  }

  public string SettingsFilePath => _settings.FilePath;

  public string StatusMessage { get => _statusMessage; private set => SetProperty(ref _statusMessage, value); }

  public bool CanCloseDialog() => !IsBrowsing;

  public void OnDialogClosed()
  {
  }

  public void OnDialogOpened(IDialogParameters parameters)
  {
    var settings = _settings.Current;
    General.CheckForUpdatesOnStartup = settings.CheckForUpdatesOnStartup;
    General.IncludePrereleaseUpdates = settings.IncludePrereleaseUpdates;
    Compiler.CompilerPath = settings.CompilerPath;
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

    foreach (var category in Categories)
      if (category.Key.Equals(categoryKey, StringComparison.OrdinalIgnoreCase))
      {
        SelectedCategory = category;
        break;
      }

    ErrorMessage = _settings.LoadError ?? string.Empty;
    StatusMessage = string.Empty;
  }

  /// <summary>Mirrors compiler browsing state and errors in the dialog footer.</summary>
  /// <param name="sender">The compiler page that raised the notification.</param>
  /// <param name="e">The property that changed.</param>
  private void OnCompilerPropertyChanged(object? sender, PropertyChangedEventArgs e)
  {
    if (e.PropertyName == nameof(Compiler.IsBrowsing))
    {
      if (Compiler.IsBrowsing)
        ErrorMessage = string.Empty;

      RaisePropertyChanged(nameof(IsBrowsing));
    }
    else if (e.PropertyName == nameof(Compiler.BrowseError))
    {
      ErrorMessage = Compiler.BrowseError;
    }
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
          foreach (var category in Categories)
            if (ReferenceEquals(category.Page, page.Value))
              SelectedCategory = category;
          return false;
        }

        addinOptions.Add(page.Key, values);
      }

      var settings = _settings.Current with
      {
        CheckForUpdatesOnStartup = General.CheckForUpdatesOnStartup,
        IncludePrereleaseUpdates = General.IncludePrereleaseUpdates,
        CompilerPath = Compiler.CompilerPath.Trim(),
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
}
