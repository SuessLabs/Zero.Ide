// Copyright Xeno Innovations, Inc. 2026
// See the LICENSE file in the project root for more information.

using System.Collections.Generic;
using Zero.Ide.Extensibility;

namespace Zero.Ide.ViewModels.Options;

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
  }

  public IReadOnlyList<AddinOptionField> Fields { get; }

  internal IReadOnlyDictionary<string, string> GetValues()
  {
    var values = new Dictionary<string, string>();
    foreach (var field in Fields)
      if (field.Definition.IsEnabled)
        values.Add(field.Definition.Key, field.Value.Trim());
    return values;
  }

  internal void Load(IReadOnlyDictionary<string, string> settings)
  {
    foreach (var field in Fields)
    {
      var value = settings.GetValueOrDefault(field.Definition.Key);
      field.Value = string.IsNullOrWhiteSpace(value) ? field.Definition.DefaultValue : value;
    }
  }

  internal string? Validate(IReadOnlyDictionary<string, string> values) => _provider.Validate(values);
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
