// Copyright Xeno Innovations, Inc. 2026
// See the LICENSE file in the project root for more information.

using System;
using System.Collections.Generic;
using System.Xml.Linq;
using Avalonia.Controls;
using Avalonia.Data;
using Avalonia.Layout;
using Avalonia.Media;

namespace Zero.Ide.Extensibility.Dialogs;

/// <summary>Optional form builder for pages backed by editable strings and switches.</summary>
public abstract class ProjectFormPage : ProjectPropertiesPage
{
  private readonly List<Control> _controls = [];
  private readonly Dictionary<string, PropertyField> _fields = new(StringComparer.Ordinal);

  public IReadOnlyDictionary<string, PropertyField> Fields => _fields;

  public override UserControl CreatePage()
  {
    var form = new StackPanel { Spacing = 16, MaxWidth = 640, HorizontalAlignment = HorizontalAlignment.Stretch };
    foreach (var control in _controls)
      form.Children.Add(control);

    return new UserControl { Content = form, DataContext = this };
  }

  protected void Field(string key, string label, string? value, bool multiline = false, string? hint = null)
  {
    var field = AddField(key, value ?? "");
    var input = new TextBox
    {
      AcceptsReturn = multiline,
      MinHeight = multiline ? 88 : 32,
      Watermark = hint,
      DataContext = field,
    };

    input.Bind(TextBox.TextProperty, new Binding(nameof(PropertyField.Value)) { Mode = BindingMode.TwoWay });
    _controls.Add(new StackPanel { Spacing = 5, Children = { new TextBlock { Text = label }, input } });
  }

  protected void Note(string text) => _controls.Add(new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap, Opacity = 0.8 });

  protected void Switch(string key, string label, bool value)
  {
    var field = AddField(key, value ? "true" : "false");
    var input = new CheckBox { Content = label, DataContext = field };
    input.Bind(CheckBox.IsCheckedProperty, new Binding(nameof(PropertyField.Checked)) { Mode = BindingMode.TwoWay });
    _controls.Add(input);
  }

  protected string Value(string key) => _fields[key].Value;

  protected void WriteFields(XElement element)
  {
    foreach (var pair in _fields)
      element.SetAttributeValue(pair.Key, pair.Value.Value.Length == 0 ? null : pair.Value.Value);
  }

  private PropertyField AddField(string key, string value)
  {
    var field = new PropertyField(value, Context.MarkChanged);
    _fields.Add(key, field);
    return field;
  }
}
