// Copyright Xeno Innovations, Inc. 2026
// See the LICENSE file in the project root for more information.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Moq;
using Prism.Dialogs;
using Zero.Ide.Addins;
using Zero.Ide.Addins.WelcomeNews;
using Zero.Ide.Core.Services;
using Zero.Ide.Docking;
using Zero.Ide.Extensibility.Welcome;
using Zero.Ide.Services.Dialogs;
using Zero.Ide.ViewModels;
using Zero.Ide.ViewModels.Editor;
using Zero.Ide.ViewModels.Options;
using Zero.Ide.Views.Options;
using Zero.Ide.Views.Welcome;

namespace Zero.Ide.Tests;

[TestClass]
public sealed class WelcomeNewsTests
{
  public TestContext TestContext { get; set; }

  [TestMethod]
  public async Task EnabledFeedsReturnHeadlinesEvenWhenAnotherFeedFailsAsync()
  {
    using var handler = new FixtureHandler();
    using var client = new HttpClient(handler);
    var provider = new WelcomeNewsProvider(client);
    var settings = new Dictionary<string, string>
    {
      ["SuessLabsZero"] = "true",
      ["HackerNews"] = "true",
      ["HackTheBox"] = "false",
      ["CustomFeed"] = "https://example.org/feed.xml",
    };

    var result = await provider.ReadNewsAsync(settings, CancellationToken.None);
    Assert.AreSequenceEqual(
      ["https://news.ycombinator.com/rss", "https://example.org/feed.xml"],
      [.. handler.Requests],
      Microsoft.VisualStudio.TestTools.UnitTesting.SequenceOrder.InAnyOrder);

    Assert.IsTrue(result.HasUnavailableFeed);
    Assert.HasCount(1, result.Articles);
    Assert.AreEqual("A headline", result.Articles[0].Title);
    Assert.AreEqual(new Uri("https://news.ycombinator.com/story"), result.Articles[0].Link);
  }

  [TestMethod]
  public async Task OptionsPageLoadsFromAddinAndSavesValidFeedsAsync()
  {
    var fixture = Directory.CreateTempSubdirectory("zero-welcome-news-");
    try
    {
      using var addins = new AddinHost();
      addins.Discover(Path.Combine(fixture.FullName, "registry"), AppContext.BaseDirectory, Path.Combine(fixture.FullName, "packages"));
      var path = Path.Combine(fixture.FullName, "settings.ini");

      await HeadlessTest.RunAsync(() =>
      {
        var settings = new IniSettingsService(path);
        var options = new OptionsDialogViewModel(settings, addins);
        var parameters = new DialogParameters { { OptionsDialogViewModel.CategoryKeyParameter, "welcome-page" } };

        options.OnDialogOpened(parameters);
        Assert.AreEqual("Welcome Page", options.PageTitle);

        var environment = options.Categories.Single(c => c.Title == "Environment");
        Assert.AreSame(environment.Children.Single(c => c.Title == "Welcome Page"), options.SelectedCategory);

        var page = (AddinOptionsViewModel)options.SelectedCategory!.Page;
        Assert.AreEqual("https://www.hackthebox.com/blog/tag/news/rss.xml", page.Fields[2].Definition.Hint);

        var window = new Window { Content = new OptionsDialogView { DataContext = options }, Width = 900, Height = 750 };
        try
        {
          window.Show();
          Dispatcher.UIThread.RunJobs();
          window.UpdateLayout();
          var checkboxes = window.GetVisualDescendants().OfType<CheckBox>().Where(c => c.IsVisible).ToArray();

          Assert.AreSequenceEqual(
            ["SuessLabs Zero", "Hacker News", "Hack The Box News"],
            checkboxes.Select(c => c.Content).ToArray());

          Assert.IsFalse(checkboxes[0].IsEffectivelyEnabled);

          checkboxes[1].IsChecked = true;
          page.Fields[3].Value = "file:///tmp/feed.xml";
          options.CmdApply.Execute();

          Assert.Contains("HTTP or HTTPS", options.ErrorMessage);
          Assert.IsFalse(File.Exists(path));

          page.Fields[3].Value = "https://example.org/news.xml";
          options.CmdApply.Execute();
          Assert.AreEqual("Settings saved.", options.StatusMessage);

          var saved = new IniSettingsService(path).ReadAddinOptions("welcome-page");
          Assert.AreEqual("true", saved["HackerNews"]);
          Assert.AreEqual("https://example.org/news.xml", saved["CustomFeed"]);

          page.Fields[3].Value = "https://example.org/draft.xml";
          options.OnDialogOpened(parameters);
          Assert.AreEqual("https://example.org/news.xml", page.Fields[3].Value);
        }
        finally
        {
          window.Close();
        }
      });
    }
    finally
    {
      fixture.Delete(recursive: true);
    }
  }

  [TestMethod]
  public async Task SavingWelcomeOptionsRefreshesTheOpenNewsColumnAsync()
  {
    var fixture = Directory.CreateTempSubdirectory("zero-welcome-refresh-");
    try
    {
      await HeadlessTest.RunAsync(async () =>
      {
        using var client = new HttpClient(new FixtureHandler());
        var settings = new IniSettingsService(Path.Combine(fixture.FullName, "settings.ini"));

        using var shell = new MainWindowViewModel(new EditorViewModel(), Mock.Of<IEditorDialogService>(), settings);

        var document = new WelcomePageDocument(shell, new IdeWelcomePage("Welcome", ""), new WelcomeNewsProvider(client));
        var view = new WelcomePageView { DataContext = document };
        var window = new Window { Content = view, Width = 900, Height = 750 };

        try
        {
          window.Show();
          Assert.IsEmpty(document.Articles);
          var refreshed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

          document.PropertyChanged += (_, e) =>
          {
            if (e.PropertyName == nameof(WelcomePageDocument.Articles) && document.Articles.Count > 0)
              refreshed.TrySetResult();
          };
          settings.Save(settings.Ide, new Dictionary<string, IReadOnlyDictionary<string, string>>
          {
            ["welcome-page"] = new Dictionary<string, string> { ["HackerNews"] = "true" },
          });

          await refreshed.Task.WaitAsync(TimeSpan.FromSeconds(5), TestContext.CancellationToken);

          Dispatcher.UIThread.RunJobs();
          window.UpdateLayout();
          Assert.Contains(block => block.Text == "A headline", view.GetVisualDescendants().OfType<TextBlock>());
        }
        finally
        {
          window.Close();
        }
      });
    }
    finally
    {
      fixture.Delete(recursive: true);
    }
  }

  private sealed class FixtureHandler : HttpMessageHandler
  {
    public List<string> Requests { get; } = [];

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
      var uri = request.RequestUri!;
      Requests.Add(uri.AbsoluteUri);
      if (uri.Host != "news.ycombinator.com")
        return Task.FromResult(new HttpResponseMessage(HttpStatusCode.ServiceUnavailable));

      return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
      {
        RequestMessage = request,
        Content = new StringContent("""
          <rss version="2.0"><channel>
            <item><title>A headline</title><link>/story</link></item>
            <item><title>Invalid</title><link>file:///tmp/story</link></item>
            <item><title>Duplicate</title><link>/story</link></item>
          </channel></rss>
          """),
      });
    }
  }
}
