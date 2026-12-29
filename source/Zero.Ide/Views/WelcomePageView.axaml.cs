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

namespace Zero.Ide.Views;

internal partial class WelcomePageView : UserControl
{
  private WelcomePageDocument? _document;
  private bool _isAttached;
  private CancellationTokenSource? _refresh;

  public WelcomePageView() => InitializeComponent();

  protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
  {
    base.OnAttachedToVisualTree(e);
    _isAttached = true;
    ConnectDocument();
  }

  protected override void OnDataContextChanged(EventArgs e)
  {
    base.OnDataContextChanged(e);
    ConnectDocument();
  }

  protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
  {
    _isAttached = false;
    ConnectDocument();
    base.OnDetachedFromVisualTree(e);
  }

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
