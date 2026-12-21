// Copyright Xeno Innovations, Inc. 2026
// See the LICENSE file in the project root for more information.

using System;

namespace Zero.Ide.Models;

public sealed record IdeSettings
{
  public static IdeSettings Default { get; } = new();

  /// <summary>Gets whether the IDE checks for updates after the main window opens.</summary>
  public bool CheckForUpdatesOnStartup { get; init; } = true;

  /// <summary>Gets whether update checks include published prereleases.</summary>
  public bool IncludePrereleaseUpdates { get; init; }

  public IdeTheme Theme { get; init; } = IdeTheme.System;

  public string FontFamily { get; init; } = "Cascadia Code, Consolas, Menlo, monospace";

  public double FontSize { get; init; } = 14;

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
