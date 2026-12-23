// Copyright Xeno Innovations, Inc. 2026
// See the LICENSE file in the project root for more information.

using System;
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

namespace Zero.Ide.Addins.Pomodoro;

public sealed class PomodoroView : Button
{
  private readonly MenuItem _long = new() { Header = $"Take long break ({PomodoroTimer.DurationLongBreak} min)" };
  private readonly MenuItem _pause = new();
  private readonly MenuItem _short = new() { Header = $"Take short break ({PomodoroTimer.DurationShortBreak} min)" };
  private readonly MenuItem _start = new() { Header = $"Start ({PomodoroTimer.DurationFocus} min)" };
  private readonly TextBlock _status = new() { VerticalAlignment = VerticalAlignment.Center, FontSize = 12 };
  private readonly MenuItem _stop = new() { Header = "Stop" };
  private readonly DispatcherTimer _ticker = new() { Interval = TimeSpan.FromMilliseconds(250) };
  private readonly PomodoroTimer _timer = new(TimeProvider.System);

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
      Items = { _start, _short, _long, new Separator(), _pause, _stop },
    };

    // Wire up event handlers for menu item clicks and the ticker tick event.
    _start.Click += async (_, _) => await UpdateAsync(TimerAction.Start);
    _short.Click += async (_, _) => await UpdateAsync(TimerAction.ShortBreak);
    _long.Click += async (_, _) => await UpdateAsync(TimerAction.LongBreak);
    _pause.Click += async (_, _) => await UpdateAsync(_timer.Running ? TimerAction.Pause : TimerAction.Resume);
    _stop.Click += async (_, _) => await UpdateAsync(TimerAction.Stop);
    _ticker.Tick += async (_, _) => await UpdateAsync(null);

    Refresh();
  }

  protected override Type StyleKeyOverride => typeof(Button);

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
    using var stream = typeof(PomodoroView).Assembly.GetManifestResourceStream("Zero.Ide.Addins.Pomodoro.Tomato.svg")!;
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
    _start.IsEnabled = _short.IsEnabled = _long.IsEnabled = _timer.State == PhaseState.Idle;
    _pause.IsEnabled = _stop.IsEnabled = _timer.State != PhaseState.Idle;
    _pause.Header = _timer.State == PhaseState.Paused ? "Resume" : "Pause";
    _ticker.IsEnabled = _timer.Running && this.IsAttachedToVisualTree();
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
