// Copyright Xeno Innovations, Inc. 2026
// See the LICENSE file in the project root for more information.

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Threading.Tasks;
using System.Xml.Linq;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Shapes;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Zero.Ide.Extensibility.Options;

namespace Zero.Ide.Addins.Pomodoro;

public sealed class PomodoroView : Button, IAddinOptionsConsumer
{
  private const string PomodoroSvg = "Zero.Ide.Addins.Pomodoro.Tomato.svg";
  private const int RefreshIntervalMs = 1000;
  private const string StatusPause = "Pause";
  private const string StatusResume = "Resume";

  private readonly MenuItem _mnuLongBreak = new();
  private readonly MenuItem _mnuPause = new();
  private readonly MenuItem _mnuShortBreak = new();
  private readonly MenuItem _mnuStart = new();
  private readonly MenuItem _mnuStop = new() { Header = "Stop" };
  private readonly TextBlock _status = new() { VerticalAlignment = VerticalAlignment.Center, FontSize = 12 };
  private readonly DispatcherTimer _ticker = new() { Interval = TimeSpan.FromMilliseconds(RefreshIntervalMs) };
  private readonly PomodoroTimer _timer = new(TimeProvider.System);

  private bool _showTitleWhenIdle = true;

  public PomodoroView()
  {
    AutomationProperties.SetName(this, "Pomodoro timer");
    Background = Brushes.Transparent;
    BorderThickness = new Thickness(0);
    Padding = new Thickness(4, 0);
    MinHeight = 0;

    Content = new StackPanel
    {
      Orientation = Orientation.Horizontal,
      Spacing = 6,
      Children = { Tomato(), _status },
    };

    ContextMenu = new ContextMenu
    {
      Items = { _mnuStart, _mnuShortBreak, _mnuLongBreak, new Separator(), _mnuPause, _mnuStop },
    };

    // Wire up event handlers for menu item clicks and the ticker tick event.
    _mnuStart.Click += async (_, _) => await UpdateAsync(TimerAction.Start);
    _mnuShortBreak.Click += async (_, _) => await UpdateAsync(TimerAction.ShortBreak);
    _mnuLongBreak.Click += async (_, _) => await UpdateAsync(TimerAction.LongBreak);
    _mnuPause.Click += async (_, _) => await UpdateAsync(_timer.Running ? TimerAction.Pause : TimerAction.Resume);
    _mnuStop.Click += async (_, _) => await UpdateAsync(TimerAction.Stop);
    _ticker.Tick += async (_, _) => await UpdateAsync(null);

    SetDurations(Durations.Default);
    Refresh();
  }

  public string OptionsKey => PomodoroOptions.SectionKey;

  protected override Type StyleKeyOverride => typeof(Button);

  public void ApplyOptions(IReadOnlyDictionary<string, string> values)
  {
    _showTitleWhenIdle = !bool.TryParse(values.GetValueOrDefault(PomodoroOptions.ShowTitleWhenIdle), out var show) || show;
    SetDurations(PomodoroOptions.Read(values));
    Refresh();
  }

  protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
  {
    base.OnAttachedToVisualTree(e);
    Refresh();
  }

  protected override void OnClick()
  {
    base.OnClick();
    ContextMenu!.Open(this);
  }

  protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
  {
    _ticker.Stop();
    ContextMenu?.Close();

    base.OnDetachedFromVisualTree(e);
  }

  // The embedded SVG uses only filled paths in a 24-unit viewBox.
  private static Viewbox Tomato()
  {
    using var stream = typeof(PomodoroView).Assembly.GetManifestResourceStream(PomodoroSvg)!;
    var canvas = new Canvas { Width = 24, Height = 24 };

    foreach (var path in XElement.Load(stream).Elements())
    {
      canvas.Children.Add(new Path
      {
        Data = StreamGeometry.Parse((string)path.Attribute("d")!),
        Fill = Brush.Parse((string)path.Attribute("fill")!),
      });
    }

    return new Viewbox { Width = 18, Height = 18, Child = canvas };
  }

  private void Refresh()
  {
    _status.Text = _timer.Status;
    _status.IsVisible = _showTitleWhenIdle || _timer.State != PhaseState.Idle;
    _mnuStart.IsEnabled = _mnuShortBreak.IsEnabled = _mnuLongBreak.IsEnabled = _timer.State == PhaseState.Idle;
    _mnuPause.IsEnabled = _mnuStop.IsEnabled = _timer.State != PhaseState.Idle;
    _mnuPause.Header = _timer.State == PhaseState.Paused ? StatusResume : StatusPause;
    _ticker.IsEnabled = _timer.Running && this.IsAttachedToVisualTree();
  }

  private void SetDurations(Durations minutes)
  {
    _timer.Minutes = minutes;
    _mnuStart.Header = $"Start ({minutes.Focus} min)";
    _mnuShortBreak.Header = $"Take short break ({minutes.ShortBreak} min)";
    _mnuLongBreak.Header = $"Take long break ({minutes.LongBreak} min)";
  }

  private async Task UpdateAsync(TimerAction? action)
  {
    try
    {
      if (action.HasValue)
        await _timer.SetTimerActionAsync(action.Value);
      else
        await _timer.TickAsync();

      Refresh();
    }
    catch (Exception ex)
    {
      _ticker.Stop();
      Trace.TraceError($"Pomodoro timer failed: {ex}");
    }
  }
}
