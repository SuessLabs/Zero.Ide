// Copyright Xeno Innovations, Inc. 2026
// See the LICENSE file in the project root for more information.

using System;
using System.IO;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Threading;
using Zero.Ide.Models;
using Zero.Ide.Services;
using Zero.Ide.ViewModels;

namespace Zero.Ide.Views;

public partial class MainWindow : Window
{
  private bool _allowClose;
  private bool _confirmingClose;

  /// <summary>Gets or sets the file path supplied at application startup.</summary>
  internal string? StartupFilePath { get; set; }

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

  /// <summary>Loads add-in contributions and queues file opening and the update check after rendering.</summary>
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

    var path = StartupFilePath;
    StartupFilePath = null;
    Dispatcher.UIThread.Post(async () =>
    {
      if (!IsVisible || DataContext is not MainWindowViewModel viewModel)
        return;

      if (path is not null &&
          (ProjectWorkspaceLoader.IsManifest(path) ||
           Path.GetExtension(path).ToLowerInvariant() is SourceFileExtensions.Assembly or SourceFileExtensions.Source
             or SourceFileExtensions.NsisScript or SourceFileExtensions.NsisHeader or SourceFileExtensions.NsisAssembler))
      {
        await viewModel.OpenWorkspaceFileAsync(path);
      }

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
