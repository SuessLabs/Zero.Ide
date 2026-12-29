// Copyright Xeno Innovations, Inc. 2026
// See the LICENSE file in the project root for more information.

using System.Collections.Generic;
using Prism.Commands;
using Zero.Ide.Extensibility.Options;

namespace Zero.Ide.ViewModels.Options;

/// <summary>
///   Represents the view model for an add-in options page, exposing option fields,
///   descriptive metadata, and reset behavior from an options page provider.
/// </summary>
/// <remarks>
///   Initializes its field collection from the provider and uses provider-defined
///   defaults, captions, and validation for option values.
/// </remarks>
public sealed class AddinOptionsViewModel : ViewModelBase
{
  private readonly IOptionsPageProvider _provider;

  internal AddinOptionsViewModel(IOptionsPageProvider provider)
  {
    _provider = provider;
    var fields = new List<AddinOptionField>();

    foreach (var option in provider.Fields)
      fields.Add(new AddinOptionField(option));

    Fields = fields;

    CmdReset = new DelegateCommand(() =>
    {
      foreach (var field in Fields)
        if (field.Definition.IsEnabled)
          field.Value = field.Definition.DefaultValue;
    });
  }

  public bool CanReset => !string.IsNullOrWhiteSpace(ResetCaption);

  /// <summary>Gets the command that resets values to their default state.</summary>
  public DelegateCommand CmdReset { get; }

  /// <summary>Gets the description from the underlying provider.</summary>
  public string? Description => _provider.Description;

  /// <summary>Gets the collection of add-in option fields.</summary>
  public IReadOnlyList<AddinOptionField> Fields { get; }

  /// <summary>Gets a value indicating whether <see cref="Description"/> contains non-whitespace characters.</summary>
  public bool HasDescription => !string.IsNullOrWhiteSpace(Description);

  /// <summary>Gets the caption text for the reset action.</summary>
  public string? ResetCaption => _provider.ResetCaption;

  /// <summary>Gets a read-only dictionary of enabled field keys and their trimmed values.</summary>
  /// <remarks>Includes only fields whose definitions are enabled.</remarks>
  /// <returns>A dictionary that contains each enabled field key mapped to its trimmed value.</returns>
  internal IReadOnlyDictionary<string, string> GetValues()
  {
    var values = new Dictionary<string, string>();
    foreach (var field in Fields)
      if (field.Definition.IsEnabled)
        values.Add(field.Definition.Key, field.Value.Trim());

    return values;
  }

  /// <summary>
  ///   Loads field values from the provided settings dictionary, using each field definition's
  ///   default value when a setting is missing, empty, or whitespace.
  /// </summary>
  /// <param name="settings">A read-only dictionary of setting keys and values used to populate the fields.</param>
  internal void Load(IReadOnlyDictionary<string, string> settings)
  {
    foreach (var field in Fields)
    {
      var value = settings.GetValueOrDefault(field.Definition.Key);
      field.Value = string.IsNullOrWhiteSpace(value) ? field.Definition.DefaultValue : value;
    }
  }

  /// <summary>Validates the provided values.</summary>
  /// <param name="values">The key/value pairs to validate.</param>
  /// <returns>An error message if validation fails; otherwise, <see langword="null"/>.</returns>
  internal string? Validate(IReadOnlyDictionary<string, string> values) =>
    _provider.Validate(values);
}

public sealed class AddinOptionField(IdeOption definition) : ViewModelBase
{
  private string _value = string.Empty;

  public bool CanBrowse => Definition.BrowseFolder || Definition.FilePatterns is not null;

  public IdeOption Definition { get; } = definition;

  public bool IsChecked
  {
    get => bool.TryParse(Value, out var selected) && selected;
    set => Value = value ? "true" : "false";
  }

  public string Value
  {
    get => _value;
    set
    {
      if (SetProperty(ref _value, value ?? string.Empty))
        RaisePropertyChanged(nameof(IsChecked));
    }
  }
}
