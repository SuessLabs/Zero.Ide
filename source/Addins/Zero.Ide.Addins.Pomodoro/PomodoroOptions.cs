// Copyright Xeno Innovations, Inc. 2026
// See the LICENSE file in the project root for more information.

using System.Collections.Generic;
using System.Globalization;
using Zero.Ide.Extensibility.Options;

namespace Zero.Ide.Addins.Pomodoro;

/// <summary>Provides IDE options for configuring the idle title and Pomodoro durations in minutes.</summary>
/// <remarks>
///   Exposes Focus, Short break, and Long break fields in the Pomodoro settings section and validates each
///   value as an invariant-culture whole number from 1 to 1440.
/// </remarks>
public sealed class PomodoroOptions : IOptionsPageProvider
{
  internal const string SectionKey = "Pomodoro";
  internal const string ShowTitleWhenIdle = "ShowTitleWhenIdle";
  private const int MaximumMinutes = 1440;

  public string Description =>
    "The Pomodoro Technique alternates focused work with short breaks. Work on one task for 25 minutes, " +
    "then take a 5-minute break. After 4 focus sessions, take a 15-minute break instead.";

  public IReadOnlyList<IdeOption> Fields { get; } =
  [
    new(ShowTitleWhenIdle, "Show Pomodoro title when idle", IsCheckBox: true) { DefaultValue = "true" },
    Minutes(nameof(Durations.Focus), "Focus", Durations.Default.Focus),
    Minutes(nameof(Durations.ShortBreak), "Short break", Durations.Default.ShortBreak),
    Minutes(nameof(Durations.LongBreak), "Long break", Durations.Default.LongBreak),
  ];

  public string Key => SectionKey;

  public string ParentCategory => ToolsOptionsCategory.Environment;

  public string ResetCaption => "Recommended Pomodoro timer settings";

  public string Title => "Pomodoro";

  public string? Validate(IReadOnlyDictionary<string, string> values)
  {
    foreach (var field in Fields)
      if (!field.IsCheckBox && ReadMinutes(values, field.Key) is null)
        return $"{field.Label} must be a whole number from 1 to {MaximumMinutes}.";

    return null;
  }

  internal static Durations Read(IReadOnlyDictionary<string, string> values) => new(
    ReadMinutes(values, nameof(Durations.Focus)) ?? Durations.Default.Focus,
    ReadMinutes(values, nameof(Durations.ShortBreak)) ?? Durations.Default.ShortBreak,
    ReadMinutes(values, nameof(Durations.LongBreak)) ?? Durations.Default.LongBreak);

  /// <summary>Creates an IDE option with a display label suffixed with "(minutes)" and an invariant-culture default value.</summary>
  /// <param name="key">Option key.</param>
  /// <param name="label">Base display label.</param>
  /// <param name="value">Default duration in minutes.</param>
  /// <returns>An <see cref="IdeOption"/> initialized with the specified key, a minutes-qualified label, and the default value.</returns>
  private static IdeOption Minutes(string key, string label, int value) =>
    new(key, $"{label} (minutes)") { DefaultValue = value.ToString(CultureInfo.InvariantCulture) };

  /// <summary>Read a duration values from the provided dictionary and returns it as an integer if valid.</summary>
  /// <returns>The duration in minutes if valid; otherwise, null.</returns>
  private static int? ReadMinutes(IReadOnlyDictionary<string, string> values, string key) =>
    int.TryParse(values.GetValueOrDefault(key), NumberStyles.None, CultureInfo.InvariantCulture, out var minutes)
      && minutes is >= 1 and <= MaximumMinutes ? minutes : null;
}

/// <summary>Represents the durations for focus and break sessions in minutes.</summary>
internal sealed record Durations(int Focus, int ShortBreak, int LongBreak)
{
  /// <summary>Gets the default set of session durations.</summary>
  /// <remarks>Represents the standard Pomodoro timing preset.</remarks>
  internal static Durations Default { get; } =
    new(Focus: 25, ShortBreak: 5, LongBreak: 15);
}
