// Copyright Xeno Innovations, Inc. 2026
// See the LICENSE file in the project root for more information.

using System;
using System.Collections.Generic;
using System.Diagnostics;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Zero.Ide.Addins;
using Zero.Ide.Commands;
using Zero.Ide.Core.Services;
using Zero.Ide.Extensibility;
using Zero.Ide.Extensibility.Welcome;
using Zero.Ide.ViewModels;
using Zero.Ide.Views.Addins;

namespace Zero.Ide.Views;

/// <summary>Connects add-in contributions to the Tools menu, status bar and Welcome Page and opens the add-in manager.</summary>
public partial class MainWindow
{
  private readonly List<MenuItem> _addinMenuItems = [];

  /// <summary>Gets or sets the application-owned registry shared with the compiler service.</summary>
  internal AddinHost? Addins
  {
    get;
    set
    {
      field = value;

      // Replace Untitled before Dock measures its first tab strip.
      if (value != null && DataContext is MainWindowViewModel shell)
      {
        ShowWelcomePage();
        shell.RemoveStartupPlaceholder();
      }
    }
  }

  /// <summary>Builds the welcome page from the available contributions.</summary>
  /// <returns>The assembled welcome page model.</returns>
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
  }

  /// <summary>Looks up the provider for welcome page news.</summary>
  /// <returns>The selected news provider, or null if none is available.</returns>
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

  /// <summary>Shares one window context between Tools commands and status bar items.</summary>
  private void InitializeAddins()
  {
    if (Addins is not { } host)
      return;

    var shell = DataContext as MainWindowViewModel;
    AddinContext? context = null;
    if (shell?.Events is { } events)
    {
      context = new AddinContext(shell, events);
      InitializeToolsMenu(host, shell.Commands, context);
    }

    InitializeStatusBar(host, context, shell?.SettingsService ?? shell?.Editor.SettingsService);
  }

  /// <summary>Initializes the Status Bar Add-in endpoint for left and right regions from their configured paths.</summary>
  /// <param name="host">The host that supplies installed add-ins.</param>
  /// <param name="context">The IDE services exposed to contributions.</param>
  /// <param name="settings">The service that supplies IDE preferences.</param>
  private void InitializeStatusBar(AddinHost host, IIdeExtensionContext? context, ISettingsService? settings)
  {
    // Load status bar items from the IDE installation and the user's add-in directory
    Load(StatusBarLeft, AddinPath.IdeStatusBarLeft);
    Load(StatusBarRight, AddinPath.IdeStatusBarRight);

    void Load(StackPanel panel, string path)
    {
      try
      {
        foreach (var item in host.CreateStatusBarItems(path, settings, context))
          panel.Children.Add(item);
      }
      catch (Exception ex)
      {
        Trace.TraceError($"Could not load {path}: {ex}");
      }
    }
  }

  /// <summary>Populates the Tools menu with add-in commands.</summary>
  /// <param name="host">The host that supplies installed add-ins.</param>
  /// <param name="commands">The command service for the active shell.</param>
  /// <param name="context">The IDE services exposed to contributions.</param>
  private void InitializeToolsMenu(AddinHost host, IdeCommandService commands, IIdeExtensionContext context)
  {
    if (_addinMenuItems.Count != 0)
      return;

    try
    {
      foreach (var command in host.Discover())
      {
        if (commands.Register(command, context) is not { } action)
          continue;

        var item = new MenuItem { Header = command.Label, Command = action };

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

  /// <summary>Opens the add-in manager for the current IDE session.</summary>
  /// <param name="sender">The event source.</param>
  /// <param name="e">The routed event data.</param>
  private async void OnAddinManagerClickAsync(object? sender, RoutedEventArgs e)
  {
    if (Addins is { } host)
      await new AddinManagerWindow(host).ShowDialog(this);
  }

  /// <summary>Opens or activates the welcome tab.</summary>
  /// <param name="sender">The event source.</param>
  /// <param name="e">The routed event data.</param>
  private void OnWelcomePageClick(object? sender, RoutedEventArgs e) => ShowWelcomePage();

  /// <summary>Removes contributed menu items before their command instances are disposed.</summary>
  private void RemoveAddinMenuItems()
  {
    foreach (var item in _addinMenuItems)
      ToolsMenu.Items.Remove(item);

    _addinMenuItems.Clear();
  }

  /// <summary>Displays the welcome document in the docking layout.</summary>
  private void ShowWelcomePage()
  {
    if (DataContext is MainWindowViewModel shell)
      shell.DockFactory.ShowWelcomePage(CreateWelcomePage, GetWelcomeNewsProvider);
  }
}
