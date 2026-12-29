// Copyright Xeno Innovations, Inc. 2026
// See the LICENSE file in the project root for more information.

using System;
using System.Collections.Generic;
using Prism.Commands;
using Zero.Ide.Extensibility.Workbench;

namespace Zero.Ide.Docking;

/// <summary>Exposes tree items and a header for a host-owned add-in tool.</summary>
internal sealed class AddinTreePanel : AddinTextPanel, IIdeTreePanel
{
  private IdeTreePanelInput? _input;
  private string _inputText = string.Empty;
  private IReadOnlyList<IdeTreeItem> _items = [];

  /// <summary>Creates the panel and binds its submit command to the input state.</summary>
  public AddinTreePanel()
  {
    CmdSubmitInput = new DelegateCommand(() => Input?.Submit(InputText),
      () => Input?.CanSubmit == true && !string.IsNullOrWhiteSpace(InputText))
      .ObservesProperty(() => Input)
      .ObservesProperty(() => InputText);
  }

  /// <inheritdoc />
  public event Action? Hidden;

  /// <summary>Submits the entered text when the input and its action are ready.</summary>
  public DelegateCommand CmdSubmitInput { get; }

  /// <summary>Gets whether the panel has a text input to display.</summary>
  public bool HasInput => Input is not null;

  /// <inheritdoc />
  public IdeTreePanelInput? Input
  {
    get => _input;
    set
    {
      if (SetProperty(ref _input, value))
        OnPropertyChanged(nameof(HasInput));
    }
  }

  /// <inheritdoc />
  public string InputText
  {
    get => _inputText;
    set => SetProperty(ref _inputText, value ?? string.Empty);
  }

  /// <inheritdoc />
  public IReadOnlyList<IdeTreeItem> Items
  {
    get => _items;
    set => SetProperty(ref _items, value);
  }

  /// <summary>Notifies the add-in that its tree panel has been hidden.</summary>
  internal void NotifyHidden() => Hidden?.Invoke();
}
