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

  /// <summary>Gets the editable field models indexed by their registration keys.</summary>
  public IReadOnlyDictionary<string, PropertyField> Fields => _fields;

  /// <summary>Builds the property form from the registered controls.</summary>
  /// <returns>A user control bound to this page with the controls in registration order.</returns>
  public override UserControl CreatePage()
  {
    var form = new StackPanel { Spacing = 16, HorizontalAlignment = HorizontalAlignment.Stretch };
    foreach (var control in _controls)
      form.Children.Add(control);

    return new UserControl { Content = form, DataContext = this };
  }

  /// <summary>Adds a drop-down list bound to a project property.</summary>
  /// <param name="key">The unique field key on this page.</param>
  /// <param name="label">The visible label and accessible name of the list.</param>
  /// <param name="value">The initially selected value.</param>
  /// <param name="choices">The available values in display order.</param>
  protected void Choice(string key, string label, string value, params string[] choices)
  {
    var input = new ComboBox { ItemsSource = choices, DataContext = AddField(key, value), HorizontalAlignment = HorizontalAlignment.Stretch };
    input.Bind(ComboBox.SelectedItemProperty, new Binding(nameof(PropertyField.Value)) { Mode = BindingMode.TwoWay });
    AddInput(label, input);
  }

  /// <summary>Adds a text box bound to a project property.</summary>
  /// <param name="key">The unique field key on this page.</param>
  /// <param name="label">The visible label and accessible name of the text box.</param>
  /// <param name="value">The initial text, or null for an empty field.</param>
  /// <param name="multiline">Whether the text box accepts line breaks.</param>
  /// <param name="hint">Optional placeholder text shown when the field is empty.</param>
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
    AddInput(label, input);
  }

  /// <summary>Adds wrapped explanatory text to the form.</summary>
  /// <param name="text">The message displayed on the page.</param>
  protected void Note(string text) => _controls.Add(new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap, Opacity = 0.8 });

  /// <summary>Adds a checkbox bound to a Boolean field.</summary>
  /// <param name="key">The unique field key on this page.</param>
  /// <param name="label">The caption shown beside the checkbox.</param>
  /// <param name="value">The initial checked state.</param>
  protected void Switch(string key, string label, bool value)
  {
    var field = AddField(key, value ? "true" : "false");
    var input = new CheckBox { Content = label, DataContext = field };
    input.Bind(CheckBox.IsCheckedProperty, new Binding(nameof(PropertyField.Checked)) { Mode = BindingMode.TwoWay });
    _controls.Add(input);
  }

  /// <summary>Reads the current text of a registered field.</summary>
  /// <param name="key">The field key supplied during initialization.</param>
  /// <returns>The current field value as a string.</returns>
  protected string Value(string key) => _fields[key].Value;

  /// <summary>Writes field values as XML attributes and removes attributes for empty values.</summary>
  /// <param name="element">The draft element to update.</param>
  protected void WriteFields(XElement element)
  {
    foreach (var pair in _fields)
      element.SetAttributeValue(pair.Key, pair.Value.Value.Length == 0 ? null : pair.Value.Value);
  }

  /// <summary>Registers a field and connects edits to the project's change notification.</summary>
  /// <param name="key">Unique identifier within the page.</param>
  /// <param name="value">Initial text for the new field.</param>
  /// <returns>The field model to bind to an input control.</returns>
  private PropertyField AddField(string key, string value)
  {
    var field = new PropertyField(value, Context.MarkChanged);
    _fields.Add(key, field);
    return field;
  }

  /// <summary>Groups an input with its label and sets its accessible name.</summary>
  /// <param name="label">The text displayed above the input and announced by screen readers.</param>
  /// <param name="input">The control to append to the form.</param>
  private void AddInput(string label, Control input)
  {
    Avalonia.Automation.AutomationProperties.SetName(input, label);
    _controls.Add(new StackPanel { Spacing = 5, Children = { new TextBlock { Text = label, TextWrapping = TextWrapping.Wrap }, input } });
  }
}
