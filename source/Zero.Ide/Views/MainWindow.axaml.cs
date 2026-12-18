// Copyright Xeno Innovations, Inc. 2026
// See the LICENSE file in the project root for more information.

using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Threading;
using Zero.Ide.ViewModels;

namespace Zero.Ide.Views;

public partial class MainWindow : Window
{
  private bool _allowClose;
  private bool _confirmingClose;

  /// <summary>Gets or sets the solution or project path supplied at application startup.</summary>
  internal string? StartupWorkspacePath { get; set; }

  public MainWindow()
  {
    InitializeComponent();
    Closing += OnClosingAsync;
#if DEBUG
    this.AttachDevTools();
#endif
  }

  protected override void OnClosed(EventArgs e)
  {
    RemoveAddinMenuItems();

    if (DataContext is MainWindowViewModel viewModel)
    {
      viewModel.DockFactory.CloseFloatingWindows();
      viewModel.Dispose();
    }

    base.OnClosed(e);
  }

  /// <summary>Loads add-in contributions and queues workspace opening and the update check after rendering.</summary>
  /// <param name="e">The window open notification.</param>
  protected override void OnOpened(EventArgs e)
  {
    // On startup show only the Welcome Page and remove the placeholder "Untitled" document
    if (Addins is not null && DataContext is MainWindowViewModel shell)
    {
      ShowWelcomePage();
      shell.RemoveStartupPlaceholder();
    }

    base.OnOpened(e);
    InitializeAddins();

    var workspacePath = StartupWorkspacePath;
    StartupWorkspacePath = null;
    Dispatcher.UIThread.Post(async () =>
    {
      if (!IsVisible || DataContext is not MainWindowViewModel viewModel)
        return;

      if (workspacePath is not null)
        await viewModel.OpenWorkspaceFileAsync(workspacePath);

      if (IsVisible)
        await viewModel.CheckForUpdatesOnStartupAsync();
    }, DispatcherPriority.Background);
  }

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
}
