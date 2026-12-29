// Copyright Xeno Innovations, Inc. 2026
// See the LICENSE file in the project root for more information.

using Zero.Ide.Extensibility.Options;

namespace Zero.Ide.ViewModels.Options;

/// <summary>Exposes an add-in option as an editable field in IDE preferences.</summary>
/// <param name="definition">The field metadata and editing rules supplied by the add-in.</param>
public sealed class AddinOptionField(IdeOption definition) : ViewModelBase
{
  private string _value = string.Empty;

  /// <summary>Gets whether the field accepts a file or folder selection.</summary>
  public bool CanBrowse => Definition.BrowseFolder || Definition.FilePatterns is not null;

  /// <summary>Gets the provider's definition of this field.</summary>
  public IdeOption Definition { get; } = definition;

  /// <summary>Gets or sets the Boolean representation of the stored text.</summary>
  public bool IsChecked
  {
    get => bool.TryParse(Value, out var selected) && selected;
    set => Value = value ? "true" : "false";
  }

  /// <summary>Gets or sets the text passed to the add-in when settings are applied.</summary>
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
