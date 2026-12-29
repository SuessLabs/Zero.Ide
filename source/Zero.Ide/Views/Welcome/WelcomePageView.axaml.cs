// Copyright Xeno Innovations, Inc. 2026
// See the LICENSE file in the project root for more information.

using System;
using System.Diagnostics;
using System.Threading;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Zero.Ide.Docking;
using Zero.Ide.Extensibility.Welcome;

namespace Zero.Ide.Views.Welcome;

/// <summary>Displays recent workspaces and add-in content on the welcome tab.</summary>
internal partial class WelcomePageView : UserControl
{
  private WelcomePageDocument? _document;
  private bool _isAttached;
  private CancellationTokenSource? _refresh;

  /// <summary>Initializes the welcome page controls.</summary>
  public WelcomePageView() => InitializeComponent();

  /// <summary>Connects the welcome document when the view becomes visible.</summary>
  /// <param name="e">The visual tree attachment event data.</param>
  protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
  {
    base.OnAttachedToVisualTree(e);
    _isAttached = true;
    ConnectDocument();
  }

  /// <summary>Updates document subscriptions when the data context changes.</summary>
  /// <param name="e">The event data.</param>
  protected override void OnDataContextChanged(EventArgs e)
  {
    base.OnDataContextChanged(e);
    ConnectDocument();
  }

  /// <summary>Releases document subscriptions as the view leaves the visual tree.</summary>
  /// <param name="e">The visual tree attachment event data.</param>
  protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
  {
    _isAttached = false;
    ConnectDocument();
    base.OnDetachedFromVisualTree(e);
  }

  /// <summary>Synchronizes view subscriptions with the welcome document.</summary>
  private void ConnectDocument()
  {
    var document = _isAttached ? DataContext as WelcomePageDocument : null;
    if (ReferenceEquals(_document, document))
      return;

    if (_document?.Settings is { } previous)
      previous.SettingsChanged -= OnNewsSettingsChangedAsync;

    _refresh?.Cancel();
    _document = document;

    if (_document?.Settings is { } current)
    {
      current.SettingsChanged += OnNewsSettingsChangedAsync;
      OnNewsSettingsChangedAsync(current, EventArgs.Empty);
    }
  }

  /// <summary>Opens the selected news article.</summary>
  /// <param name="sender">The event source.</param>
  /// <param name="e">The routed event data.</param>
  private async void OnNewsArticleClickAsync(object? sender, RoutedEventArgs e)
  {
    if (sender is not Button { DataContext: IdeNewsArticle { Link: { Scheme: "http" or "https" } link } } ||
        TopLevel.GetTopLevel(this)?.Launcher is not { } launcher)
      return;

    try
    {
      await launcher.LaunchUriAsync(link);
    }
    catch (Exception ex)
    {
      Trace.TraceWarning($"Could not open the news article: {ex.Message}");
    }
  }

  /// <summary>Cancels any pending refresh and loads news using the updated settings.</summary>
  /// <param name="sender">The event source.</param>
  /// <param name="e">The event data.</param>
  private async void OnNewsSettingsChangedAsync(object? sender, EventArgs e)
  {
    if (_document is not { } document)
      return;

    _refresh?.Cancel();
    using var refresh = new CancellationTokenSource();
    _refresh = refresh;

    try
    {
      await document.RefreshNewsAsync(refresh.Token);
    }
    catch (OperationCanceledException) when (refresh.IsCancellationRequested)
    {
    }
    catch (Exception ex)
    {
      Trace.TraceWarning($"Could not refresh Welcome Page news: {ex}");
      if (!refresh.IsCancellationRequested)
        document.ShowNewsError();
    }
    finally
    {
      if (ReferenceEquals(_refresh, refresh))
        _refresh = null;
    }
  }
}
