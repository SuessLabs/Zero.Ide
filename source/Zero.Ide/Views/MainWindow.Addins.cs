// Copyright Xeno Innovations, Inc. 2026
// See the LICENSE file in the project root for more information.

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using Avalonia.Controls;
using Zero.Ide.Addins;
using Zero.Ide.Services;
using Zero.Ide.ViewModels;

namespace Zero.Ide.Views
{
  public partial class MainWindow
  {
    private AddinHost? _addinHost;
    private readonly List<MenuItem> _addinMenuItems = [];

    /// <summary>Loads Tools menu metadata from the IDE installation and the user's add-in directory.</summary>
    private void InitializeAddins()
    {
      if (_addinHost is not null || DataContext is not MainWindowViewModel { Events: { } events } shell)
        return;

      var host = new AddinHost();
      var registry = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ZeroIDE", "Addins");
      try
      {
        var commands = host.Discover(Path.Combine(registry, "Registry"), AppContext.BaseDirectory, Path.Combine(registry, "Packages"));
        var context = new AddinContext(shell.DockFactory, events);

        foreach (var command in commands)
        {
          var item = new MenuItem { Header = command.Label };

          item.Click += (_, _) =>
          {
            try { command.Execute(context); }
            catch (Exception ex) { Trace.TraceError(ex.ToString()); }
          };

          ToolsMenu.Items.Add(item);
          _addinMenuItems.Add(item);
        }

        _addinHost = host;
      }
      catch (Exception ex)
      {
        RemoveAddinMenuItems();
        host.Dispose();
        Trace.TraceError(ex.ToString());
      }
    }

    /// <summary>Removes contributed menu items before their command instances are disposed.</summary>
    private void RemoveAddinMenuItems()
    {
      foreach (var item in _addinMenuItems)
        ToolsMenu.Items.Remove(item);

      _addinMenuItems.Clear();
    }
  }
}
