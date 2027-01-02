// Copyright 2026-2027 Xeno Innovations, Inc.
// See the LICENSE file in the project root for more information.
// File: IdeSettings.cs

using System;

namespace Zero.Ide.Core.Models;

/// <summary>Stores the user's IDE preferences shared by the shell and editor views.</summary>
public sealed record IdeSettings
{
  public static IdeSettings Default { get; } = new();

  /// <summary>Gets whether the Visual Studio Based keyboard profile is active.</summary>
  public bool VisualStudioKeyboard { get; init; }

  /// <summary>Gets the custom command assignments for the Zero IDE keyboard profile.</summary>
  public string ZeroShortcuts { get; init; } = "";

  /// <summary>Gets the custom command assignments for the Visual Studio Based keyboard profile.</summary>
  public string VisualStudioShortcuts { get; init; } = "";

  /// <summary>Gets whether the IDE checks for updates after the main window opens.</summary>
  public bool CheckForUpdatesOnStartup { get; init; } = true;

  /// <summary>Gets whether update checks include published prereleases.</summary>
  public bool IncludePrereleaseUpdates { get; init; }

  public IdeTheme Theme { get; init; } = IdeTheme.System;

  public string FontFamily { get; init; } = "Cascadia Mono, Consolas, Menlo, monospace";

  public double FontSize { get; init; } = 12;

  public int IndentationSize { get; init; } = 2;

  public bool ConvertTabsToSpaces { get; init; } = true;

  public bool ShowLineNumbers { get; init; } = true;

  public bool WordWrap { get; init; }

  public bool TrimTrailingWhitespaceOnSave { get; init; }

  public void Validate()
  {
    if (!Enum.IsDefined(Theme))
      throw new ArgumentException("Select a supported color theme.");

    if (string.IsNullOrWhiteSpace(FontFamily) || FontFamily.Contains('\r') || FontFamily.Contains('\n'))
      throw new ArgumentException("Enter a font family on a single line.");

    if (!double.IsFinite(FontSize) || FontSize < 8 || FontSize > 48)
      throw new ArgumentException("Font size must be between 8 and 48.");

    if (IndentationSize < 1 || IndentationSize > 8)
      throw new ArgumentException("Indentation size must be between 1 and 8.");
  }
}
