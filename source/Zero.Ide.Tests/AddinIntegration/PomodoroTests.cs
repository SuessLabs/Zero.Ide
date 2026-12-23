// Copyright Xeno Innovations, Inc. 2026
// See the LICENSE file in the project root for more information.

using System;
using System.Linq;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Zero.Ide.Addins;
using Zero.Ide.Addins.Pomodoro;

namespace Zero.Ide.Tests.AddinIntegration;

[TestClass]
[DoNotParallelize]
public class PomodoroTests
{
  [TestMethod]
  public async Task AllTimersPauseResumeStopAndExpireAsync()
  {
    var clock = new Clock();
    var timer = new PomodoroTimer(clock);
    Assert.AreEqual("Pomodoro", timer.Status);
    foreach (var (action, phase, minutes) in new[]
    {
      (TimerAction.Start, PhaseState.Focus, 25),
      (TimerAction.ShortBreak, PhaseState.ShortBreak, 5),
      (TimerAction.LongBreak, PhaseState.LongBreak, 15),
    })
    {
      await timer.SetTimerActionAsync(action);
      Assert.AreEqual(phase, timer.State);
      Assert.AreEqual($"{minutes:00}:00", timer.Status);

      clock.Advance(61);
      await timer.SetTimerActionAsync(TimerAction.Pause);

      Assert.AreEqual(PhaseState.Paused, timer.State);

      clock.Advance(3600);
      await timer.TickAsync();

      Assert.AreEqual($"\u23F8 {minutes - 2:00}:59", timer.Status);

      await timer.SetTimerActionAsync(TimerAction.Resume);

      Assert.AreEqual(phase, timer.State);
      Assert.AreEqual($"{minutes - 2:00}:59", timer.Status);

      clock.Advance(minutes * 60 - 61);
      await timer.TickAsync();

      Assert.AreEqual(PhaseState.Idle, timer.State);
      Assert.AreEqual("Pomodoro", timer.Status);

      await timer.SetTimerActionAsync(action);
      await timer.SetTimerActionAsync(TimerAction.Stop);

      Assert.AreEqual(PhaseState.Idle, timer.State);

      await timer.SetTimerActionAsync(action);
      await timer.SetTimerActionAsync(TimerAction.Pause);
      await timer.SetTimerActionAsync(TimerAction.Stop);

      Assert.AreEqual(PhaseState.Idle, timer.State);
    }
  }

  [TestMethod]
  public async Task RightStatusBarHostsClickableTimerAsync() => await HeadlessTest.RunAsync(async () =>
    {
      var host = AddinHost.Default;
      Assert.DoesNotContain(item => item is PomodoroView, host.CreateStatusBarItems(AddinPath.IdeStatusBarLeft));

      var view = host.CreateStatusBarItems(AddinPath.IdeStatusBarRight).OfType<PomodoroView>().Single();
      var window = new Window { Content = view, Width = 170, Height = 40 };
      try
      {
        window.Show();
        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();

        var label = view.GetVisualDescendants().OfType<TextBlock>().Single();

        Assert.AreEqual("Pomodoro", label.Text);

        var menu = view.ContextMenu!;
        var items = menu.Items.OfType<MenuItem>().ToArray();

        Assert.AreSequenceEqual(
          ["Start (25 min)", "Take short break (5 min)", "Take long break (15 min)", "Pause", "Stop"],
          [.. items.Select(item => (string)item.Header!)]);

        Assert.IsInstanceOfType<Separator>(menu.Items[3]);
        Assert.IsFalse(items[3].IsEnabled);
        Assert.IsFalse(items[4].IsEnabled);

        var point = label.TranslatePoint(new Point(3, 4), window)!.Value;
        window.MouseDown(point, MouseButton.Left);
        window.MouseUp(point, MouseButton.Left);

        Dispatcher.UIThread.RunJobs();
        Assert.IsTrue(menu.IsOpen);

        menu.Close();

        await SelectAsync(0, "25:00");
        Assert.IsFalse(items[1].IsEnabled);

        await SelectAsync(3, "\u23F8 25:00");
        Assert.AreEqual("Resume", items[3].Header);

        await SelectAsync(3, "25:00");
        await SelectAsync(4, "Pomodoro");

        async Task SelectAsync(int index, string expected)
        {
          items[index].RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
          for (var i = 0; i < 50 && label.Text != expected; i++)
            await Task.Delay(5, TestContext.CancellationToken);

          Assert.AreEqual(expected, label.Text);
        }
      }
      finally
      {
        window.Close();
      }
    });

  private sealed class Clock : TimeProvider
  {
    private long _ticks;

    public override long TimestampFrequency => TimeSpan.TicksPerSecond;

    public void Advance(int seconds) => _ticks += TimeSpan.FromSeconds(seconds).Ticks;

    public override long GetTimestamp() => _ticks;
  }

  public TestContext TestContext { get; set; }
}
