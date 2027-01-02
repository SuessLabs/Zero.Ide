// Copyright Xeno Innovations, Inc. 2026
// See the LICENSE file in the project root for more information.

using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Prism.Dialogs;
using Zero.Ide.Addins;
using Zero.Ide.Addins.Pomodoro;
using Zero.Ide.Core.Services;
using Zero.Ide.ViewModels.Options;
using Zero.Ide.Views.Options;

namespace Zero.Ide.Tests.AddinIntegration;

[TestClass]
[DoNotParallelize]
public class PomodoroTests
{
  private string _directory = string.Empty;
  private string _filePath = string.Empty;
  public TestContext TestContext { get; set; }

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
  public async Task EnvironmentOptionsUpdateMenuAndPersistForNewSessionsAsync() =>
    await HeadlessTest.RunAsync(async () =>
    {
      var folder = Directory.CreateTempSubdirectory();
      var host = AddinHost.Default;
      var path = Path.Combine(folder.FullName, "settings.ini");
      var settings = new IniSettingsService(path);
      var view = host.CreateStatusBarItems(AddinPath.IdeStatusBarRight, settings).OfType<PomodoroView>().Single();
      var window = new Window { Content = view, Width = 170, Height = 40 };

      try
      {
        window.Show();
        Dispatcher.UIThread.RunJobs();

        var label = view.GetVisualDescendants().OfType<TextBlock>().Single();
        var items = view.ContextMenu!.Items.OfType<MenuItem>().ToArray();
        var options = new OptionsDialogViewModel(settings, host);

        options.OnDialogOpened(new DialogParameters());
        var category = options.Categories.Single(c => c.Title == "Environment").Children.Single(c => c.Title == "Pomodoro");
        var page = (AddinOptionsViewModel)category.Page;
        var title = page.Fields[0];

        Assert.IsTrue(title.Definition.IsCheckBox);
        Assert.IsTrue(title.IsChecked);
        Assert.IsTrue(label.IsVisible);

        var fields = page.Fields.Where(f => !f.Definition.IsCheckBox).ToArray();
        Assert.AreSequenceEqual(["25", "5", "15"], [.. fields.Select(f => f.Value)]);

        foreach (var invalid in new[] { "0", "-1", "1.5", "1441", "" })
        {
          fields[0].Value = invalid;
          options.CmdApply.Execute();
          Assert.AreSame(category, options.SelectedCategory);
          Assert.IsFalse(string.IsNullOrEmpty(options.ErrorMessage));
          Assert.AreEqual("Start (25 min)", items[0].Header);
        }

        title.IsChecked = false;
        fields[0].Value = "40";
        fields[1].Value = "8";
        fields[2].Value = "20";
        options.CmdApply.Execute();

        Assert.AreSequenceEqual(
          ["Start (40 min)", "Take short break (8 min)", "Take long break (20 min)"],
          [.. items.Take(3).Select(item => (string)item.Header!)]);

        var saved = new IniSettingsService(path).ReadAddinOptions("Pomodoro");
        Assert.AreEqual(new Durations(40, 8, 20), PomodoroOptions.Read(saved));

        Assert.IsFalse(label.IsVisible);

        window.UpdateLayout();
        var tomato = view.GetVisualDescendants().OfType<Viewbox>().Single();
        var point = tomato.TranslatePoint(new Point(9, 9), window)!.Value;
        window.MouseDown(point, MouseButton.Left);
        window.MouseUp(point, MouseButton.Left);
        Dispatcher.UIThread.RunJobs();
        Assert.IsTrue(view.ContextMenu!.IsOpen);
        view.ContextMenu.Close();

        await SelectAsync(items, label, 0, "40:00");
        Assert.IsTrue(label.IsVisible);

        await SelectAsync(items, label, 3, "\u23F8 40:00");
        Assert.IsTrue(label.IsVisible);

        fields[0].Value = "30";
        options.CmdApply.Execute();
        Assert.AreEqual("Start (30 min)", items[0].Header);

        await SelectAsync(items, label, 3, "40:00");
        await SelectAsync(items, label, 4, "Pomodoro");
        Assert.IsFalse(label.IsVisible);

        await SelectAsync(items, label, 0, "30:00");
        await SelectAsync(items, label, 4, "Pomodoro");
        await SelectAsync(items, label, 1, "08:00");
        await SelectAsync(items, label, 4, "Pomodoro");
        await SelectAsync(items, label, 2, "20:00");

        var reopened = host.CreateStatusBarItems(AddinPath.IdeStatusBarRight, new IniSettingsService(path)).OfType<PomodoroView>().Single();
        window.Content = reopened;
        Dispatcher.UIThread.RunJobs();
        Assert.IsFalse(reopened.GetVisualDescendants().OfType<TextBlock>().Single().IsVisible);

        var restored = reopened.ContextMenu!.Items.OfType<MenuItem>().Take(3);
        Assert.AreSequenceEqual(["Start (30 min)", "Take short break (8 min)", "Take long break (20 min)"],
          [.. restored.Select(item => (string)item.Header!)]);
      }
      finally
      {
        window.Close();
        folder.Delete(true);
      }
    });

  [TestInitialize]
  public void Initialize()
  {
    _directory = Path.Combine(Path.GetTempPath(), "Zero.Ide.Settings.Tests", Guid.NewGuid().ToString("N"));
    Directory.CreateDirectory(_directory);
    _filePath = Path.Combine(_directory, "settings.ini");
  }

  [TestMethod]
  [DoNotParallelize]
  public async Task PomodoroResetRestoresDraftSettingsUntilApplyAsync() =>
    await HeadlessTest.RunAsync(() =>
    {
      var service = new IniSettingsService(_filePath);

      var options = new OptionsDialogViewModel(service, AddinHost.Default);
      options.OnDialogOpened(new DialogParameters { { OptionsDialogViewModel.CategoryKeyParameter, "Pomodoro" } });

      var page = (AddinOptionsViewModel)options.SelectedCategory!.Page;
      page.Fields[0].IsChecked = false;
      page.Fields[1].Value = "40";
      page.Fields[2].Value = "8";
      page.Fields[3].Value = "20";
      options.CmdApply.Execute();

      var view = new OptionsDialogView { DataContext = options };
      var window = new Window { Content = view, Width = 820, Height = 570 };
      try
      {
        window.Show();
        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();
        var labels = view.GetVisualDescendants().OfType<TextBlock>().Where(t => t.IsEffectivelyVisible);

        Assert.Contains(t => t.Text?.Contains("Pomodoro Technique") == true, labels);
        Assert.Contains(t => t.Text == "Recommended Pomodoro timer settings", labels);

        var title = view.GetVisualDescendants().OfType<CheckBox>().Single(c => c.Content is "Show Pomodoro title when idle");
        Assert.IsFalse(title.IsChecked);

        var reset = view.GetVisualDescendants().OfType<Button>().Single(b => b.IsEffectivelyVisible && Equals(b.Content, "Reset"));
        reset.Command!.Execute(null);
        Dispatcher.UIThread.RunJobs();

        Assert.AreSequenceEqual(["25", "5", "15"],
          [.. view.GetVisualDescendants().OfType<TextBox>().Where(t => t.IsEffectivelyVisible).Select(t => t.Text!)]);

        Assert.IsTrue(title.IsChecked);
        Assert.AreEqual("40", service.ReadAddinOptions("Pomodoro")["Focus"]);

        options.CmdApply.Execute();
        var saved = new IniSettingsService(_filePath).ReadAddinOptions("Pomodoro");
        Assert.AreSequenceEqual(["true", "25", "5", "15"], [.. page.Fields.Select(f => saved[f.Definition.Key])]);
      }
      finally
      {
        window.Close();
      }
    });

  [TestMethod]
  public async Task RightStatusBarHostsClickableTimerAsync() =>
    await HeadlessTest.RunAsync(async () =>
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
        foreach (var button in new[] { MouseButton.Left, MouseButton.Right })
        {
          window.MouseDown(point, button);
          window.MouseUp(point, button);
          Dispatcher.UIThread.RunJobs();

          Assert.IsTrue(menu.IsOpen);
          Assert.AreSame(view, menu.PlacementTarget);
          Assert.AreEqual(PlacementMode.TopEdgeAlignedRight, menu.Placement);

          menu.Close();
          Dispatcher.UIThread.RunJobs();
        }

        await SelectAsync(items, label, 0, "25:00");
        Assert.IsFalse(items[1].IsEnabled);

        await SelectAsync(items, label, 3, "\u23F8 25:00");
        Assert.AreEqual("Resume", items[3].Header);

        await SelectAsync(items, label, 3, "25:00");
        await SelectAsync(items, label, 4, "Pomodoro");
      }
      finally
      {
        window.Close();
      }
    });

  private async Task SelectAsync(MenuItem[] items, TextBlock label, int index, string expected)
  {
    items[index].RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
    for (var i = 0; i < 50 && label.Text != expected; i++)
      await Task.Delay(5, TestContext.CancellationToken);

    Assert.AreEqual(expected, label.Text);
  }

  private sealed class Clock : TimeProvider
  {
    private long _ticks;

    public override long TimestampFrequency => TimeSpan.TicksPerSecond;

    public void Advance(int seconds) => _ticks += TimeSpan.FromSeconds(seconds).Ticks;

    public override long GetTimestamp() => _ticks;
  }
}
