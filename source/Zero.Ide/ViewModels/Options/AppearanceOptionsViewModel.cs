// Copyright Xeno Innovations, Inc. 2026
// See the LICENSE file in the project root for more information.

using System;
using System.Collections.Generic;
using Zero.Ide.Core.Models;
using Zero.Ide.Models;
using Zero.Ide.Themes;

namespace Zero.Ide.ViewModels.Options;

/// <summary>Holds the draft theme and editor display settings.</summary>
public sealed class AppearanceOptionsViewModel : ViewModelBase
{
  private string _fontFamily = string.Empty;
  private double _fontSize;
  private ThemeChoice _selectedTheme = IdeThemes.Choices[0];
  private bool _showLineNumbers;
  private bool _wordWrap;

  /// <summary>Gets or sets the editor typeface.</summary>
  public string FontFamily { get => _fontFamily; set => SetProperty(ref _fontFamily, value); }

  /// <summary>Gets or sets the editor font size.</summary>
  public double FontSize { get => _fontSize; set => SetProperty(ref _fontSize, value); }

  /// <summary>Gets or sets the selected IDE color theme.</summary>
  public ThemeChoice SelectedTheme { get => _selectedTheme; set => SetProperty(ref _selectedTheme, value); }

  /// <summary>Gets or sets whether the editor displays line numbers.</summary>
  public bool ShowLineNumbers { get => _showLineNumbers; set => SetProperty(ref _showLineNumbers, value); }

  /// <summary>Gets the available IDE themes.</summary>
  public IReadOnlyList<ThemeChoice> Themes => IdeThemes.Choices;

  /// <summary>Gets or sets whether long lines wrap in the editor.</summary>
  public bool WordWrap { get => _wordWrap; set => SetProperty(ref _wordWrap, value); }

  /// <summary>Selects the theme matching the saved preference.</summary>
  /// <param name="theme">The saved theme to select.</param>
  internal void SelectTheme(IdeTheme theme)
  {
    foreach (var choice in Themes)
    {
      if (choice.Value != theme)
        continue;

      SelectedTheme = choice;
      return;
    }

    throw new InvalidOperationException("The selected theme is unavailable.");
  }
}
