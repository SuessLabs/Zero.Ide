// Copyright Xeno Innovations, Inc. 2026
// See the LICENSE file in the project root for more information.

using System;
using System.Collections.Generic;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Zero.Ide.ViewModels;

namespace Zero.Ide.Views.Options;

/// <summary>Creates Options pages on demand and retains their controls for the lifetime of the dialog.</summary>
public sealed class OptionsPageHost : Grid
{
  public static readonly StyledProperty<ViewModelBase?> PageProperty =
    AvaloniaProperty.Register<OptionsPageHost, ViewModelBase?>(nameof(Page));

  private readonly Dictionary<ViewModelBase, Control> _pages = [];
  private Control? _activeView;

  /// <summary>Gets or sets the draft view model for the currently visible page.</summary>
  public ViewModelBase? Page
  {
    get => GetValue(PageProperty);
    set => SetValue(PageProperty, value);
  }

  /// <summary>Switches the visible page when the tree selection changes.</summary>
  /// <param name="change">The property change reported by Avalonia.</param>
  protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
  {
    base.OnPropertyChanged(change);
    if (change.Property != PageProperty)
      return;

    if (_activeView is not null)
      _activeView.IsVisible = false;

    _activeView = Page is { } page ? GetOrCreateView(page) : null;
    if (_activeView is not null)
      _activeView.IsVisible = true;
  }

  /// <summary>Finds the existing controls or builds the matching page template once.</summary>
  /// <param name="page">The draft view model that identifies the page.</param>
  /// <returns>The cached page control.</returns>
  private Control GetOrCreateView(ViewModelBase page)
  {
    if (_pages.TryGetValue(page, out var view))
      return view;

    view = this.FindDataTemplate(page)?.Build(page)
      ?? throw new InvalidOperationException($"No Options template is registered for {page.GetType().Name}.");
    view.DataContext = page;
    _pages.Add(page, view);
    Children.Add(view);
    return view;
  }
}
