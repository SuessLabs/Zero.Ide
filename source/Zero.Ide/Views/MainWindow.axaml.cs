// Copyright 2026-2027 Xeno Innovations, Inc.
// See the LICENSE file in the project root for more information.
// File: MainWindow.axaml.cs

using System;
using System.Diagnostics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Zero.Ide.Input;
using Zero.Ide.ViewModels;

namespace Zero.Ide.Views;

/// <summary>Handles window startup, activation and shutdown, including startup files, external change checks and close confirmation.</summary>
public partial class MainWindow : Window
{
  private bool _allowClose;
  private bool _confirmingClose;

  /// <summary>Initializes the IDE shell and its event handlers.</summary>
  public MainWindow()
  {
    InitializeComponent();
    Closing += OnClosingAsync;
    Activated += async (_, _) =>
    {
      if (DataContext is MainWindowViewModel shell)
        await shell.CheckExternalChangesAsync(force: true);
    };
#if DEBUG
    this.AttachDevTools();
#endif
  }

  /// <summary>Gets or sets the file path supplied at application startup.</summary>
  internal string? StartupFilePath { get; set; }

  /// <summary>Releases window resources after the shell closes.</summary>
  /// <param name="e">The event data.</param>
  protected override void OnClosed(EventArgs e)
  {
    StatusBarLeft.Children.Clear();
    StatusBarRight.Children.Clear();

    RemoveAddinMenuItems();

    if (DataContext is MainWindowViewModel viewModel)
    {
      viewModel.WelcomePageRequested -= ShowWelcomePage;
      viewModel.DockFactory.CloseFloatingWindows();
      viewModel.Dispose();
    }

    base.OnClosed(e);
  }

  /// <summary>Loads add-in contributions and queues file opening and the update check after rendering.</summary>
  /// <param name="e">The window open notification.</param>
  protected override void OnOpened(EventArgs e)
  {
    if (DataContext is MainWindowViewModel shell)
    {
      shell.WelcomePageRequested += ShowWelcomePage;
      KeyboardShortcuts.Attach(this, shell);
    }

    base.OnOpened(e);

    InitializeAddins();

    var path = StartupFilePath;
    StartupFilePath = null;
    Dispatcher.UIThread.Post(async () =>
    {
      if (!IsVisible || DataContext is not MainWindowViewModel viewModel)
        return;

      await viewModel.StartSessionAsync();
      if (!string.IsNullOrWhiteSpace(path))
        await viewModel.OpenWorkspaceFileAsync(path);

      if (IsVisible)
        await viewModel.CheckForUpdatesOnStartupAsync();
    }, DispatcherPriority.Background);
  }

  /// <summary>Checks for unsaved work before allowing the shell to close.</summary>
  /// <param name="sender">The event source.</param>
  /// <param name="e">The window closing event data.</param>
  private async void OnClosingAsync(object? sender, WindowClosingEventArgs e)
  {
    if (_allowClose || DataContext is not MainWindowViewModel viewModel)
      return;

    e.Cancel = true;

    if (_confirmingClose)
      return;

    _confirmingClose = true;

    try
    {
      if (await viewModel.CanCloseAsync())
      {
        _allowClose = true;
        Dispatcher.UIThread.Post(Close);
      }
    }
    finally
    {
      _confirmingClose = false;
    }
  }

  /// <summary>Opens the selected help link.</summary>
  /// <param name="sender">The event source.</param>
  /// <param name="e">The routed event data.</param>
  private async void OnHelpLinkClickAsync(object? sender, RoutedEventArgs e)
  {
    if (sender is not MenuItem { Tag: string address })
      return;

    try
    {
      await Launcher.LaunchUriAsync(new Uri(address));
    }
    catch (Exception ex)
    {
      Trace.TraceWarning($"Could not open {address}: {ex.Message}");
    }
  }
}
