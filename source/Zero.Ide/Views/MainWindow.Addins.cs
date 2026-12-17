// Copyright Xeno Innovations, Inc. 2026
// See the LICENSE file in the project root for more information.

using System;
using System.Collections.Generic;
using System.Diagnostics;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Zero.Ide.Addins;
using Zero.Ide.Extensibility;
using Zero.Ide.Services;
using Zero.Ide.ViewModels;

namespace Zero.Ide.Views;

public partial class MainWindow
{
  private readonly List<MenuItem> _addinMenuItems = [];

  /// <summary>Gets or sets the application-owned registry shared with the compiler service.</summary>
  internal AddinHost? Addins { get; set; }

  private IdeWelcomePage CreateWelcomePage()
  {
    try
    {
      if (Addins?.CreateWelcomePage() is { } page)
        return page;
    }
    catch (Exception ex)
    {
      Trace.TraceError(ex.ToString());
    }

    return new IdeWelcomePage(
      "Welcome to Zero IDE",
      "Write it. Build it. Develop at ground Zero!");
      ////"Open a .zero solution or a .zproj project to build and debug from the IDE.");
  }

  private IWelcomeNewsProvider? GetWelcomeNewsProvider()
  {
    try
    {
      return Addins?.GetWelcomeNewsProvider();
    }
    catch (Exception ex)
    {
      Trace.TraceError(ex.ToString());
      return null;
    }
  }

  /// <summary>Loads Tools menu metadata from the IDE installation and the user's add-in directory.</summary>
  private void InitializeAddins()
  {
    if (_addinMenuItems.Count != 0 || Addins is not { } host ||
        DataContext is not MainWindowViewModel { Events: { } events } shell)
      return;

    try
    {
      var commands = host.Discover();
      var context = new AddinContext(shell.DockFactory, events, () => shell.SolutionExplorer.WorkspacePath);

      foreach (var command in commands)
      {
        var item = new MenuItem { Header = command.Label };

        item.Click += (_, _) =>
        {
          try { command.Execute(context); }
          catch (Exception ex) { Trace.TraceError(ex.ToString()); }
        };

        // Insert menu items either before or at the end
        if (command.BeforeOptions)
          ToolsMenu.Items.Insert(ToolsMenu.Items.IndexOf(ToolsOptionsItem), item);
        else
          ToolsMenu.Items.Add(item);

        _addinMenuItems.Add(item);
      }
    }
    catch (Exception ex)
    {
      RemoveAddinMenuItems();
      Trace.TraceError(ex.ToString());
    }
  }

  private async void OnAddinManagerClickAsync(object? sender, RoutedEventArgs e)
  {
    if (Addins is { } host)
      await new AddinManagerWindow(host).ShowDialog(this);
  }

  private void OnWelcomePageClick(object? sender, RoutedEventArgs e) => ShowWelcomePage();

  /// <summary>Removes contributed menu items before their command instances are disposed.</summary>
  private void RemoveAddinMenuItems()
  {
    foreach (var item in _addinMenuItems)
      ToolsMenu.Items.Remove(item);

    _addinMenuItems.Clear();
  }

  private void ShowWelcomePage()
  {
    if (DataContext is MainWindowViewModel shell)
      shell.DockFactory.ShowWelcomePage(CreateWelcomePage, GetWelcomeNewsProvider);
  }
}
