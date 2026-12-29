// Copyright Xeno Innovations, Inc. 2026
// See the LICENSE file in the project root for more information.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using System.Xml;
using System.Xml.Linq;
using Zero.Ide.Extensibility.Options;
using Zero.Ide.Extensibility.Welcome;

namespace Zero.Ide.Addins.WelcomeNews;

public sealed class WelcomeNewsProvider : IOptionsPageProvider, IWelcomeNewsProvider
{
  private const int ArticleLimit = 12;
  private const string FeedHackerNews = "https://news.ycombinator.com/rss";
  private const string FeedHackTheBox = "https://www.hackthebox.com/blog/tag/news/rss.xml";
  private const int FeedSizeLimit = 2 * 1024 * 1024;
  private const string HttpAgent = "ZeroIDE/1.0";

  private static readonly XNamespace Atom = "http://www.w3.org/2005/Atom";

  private static readonly HttpClient SharedClient = new()
  {
    Timeout = TimeSpan.FromSeconds(12),
    MaxResponseContentBufferSize = FeedSizeLimit,
  };

  private readonly HttpClient _client;

  public WelcomeNewsProvider() : this(SharedClient)
  {
  }

  internal WelcomeNewsProvider(HttpClient client) => _client = client;

  public IReadOnlyList<IdeOption> Fields { get; } =
  [
    new("SuessLabsZero", "SuessLabs Zero", IsCheckBox: true, Hint: "URL to be determined", IsEnabled: false),
    new("HackerNews", "Hacker News", IsCheckBox: true, Hint: FeedHackerNews),
    new("HackTheBox", "Hack The Box News", IsCheckBox: true, Hint: FeedHackTheBox),
    new("CustomFeed", "Custom RSS feed URL", Hint: "Enter an HTTP or HTTPS URL."),
  ];

  public string Key => "welcome-page";

  public string OptionsKey => Key;

  public string ParentCategory => ToolsOptionsCategory.Environment;

  public string Title => "Welcome Page";

  public async Task<IdeWelcomeNews> ReadNewsAsync(IReadOnlyDictionary<string, string> settings, CancellationToken cancellationToken)
  {
    var feeds = new HashSet<Uri>();
    if (IsChecked("HackerNews"))
      feeds.Add(new Uri(FeedHackerNews));

    if (IsChecked("HackTheBox"))
      feeds.Add(new Uri(FeedHackTheBox));

    if (settings.GetValueOrDefault("CustomFeed") is { Length: > 0 } custom && TryWebUri(null, custom, out var customUri))
      feeds.Add(customUri);

    var requests = new List<Task<List<(IdeNewsArticle Article, DateTimeOffset Published)>?>>();
    foreach (var feed in feeds)
      requests.Add(ReadFeedAsync(feed, cancellationToken));

    var articles = new List<(IdeNewsArticle Article, DateTimeOffset Published)>();
    var failed = false;
    foreach (var result in await Task.WhenAll(requests).ConfigureAwait(false))
    {
      if (result is null)
        failed = true;
      else
        articles.AddRange(result);
    }

    articles.Sort(static (a, b) => b.Published.CompareTo(a.Published));
    var seen = new HashSet<Uri>();
    var results = new List<IdeNewsArticle>();

    foreach (var entry in articles)
    {
      if (seen.Add(entry.Article.Link))
        results.Add(entry.Article);

      if (results.Count == ArticleLimit)
        break;
    }

    return new IdeWelcomeNews(results, failed);

    bool IsChecked(string key) => bool.TryParse(settings.GetValueOrDefault(key), out var enabled) && enabled;
  }

  public string? Validate(IReadOnlyDictionary<string, string> values)
  {
    var custom = values.GetValueOrDefault("CustomFeed");
    return string.IsNullOrWhiteSpace(custom) || TryWebUri(null, custom.Trim(), out _)
      ? null
      : "Enter a valid HTTP or HTTPS URL for the custom RSS feed.";
  }

  private static bool TryWebUri(Uri? baseUri, string? text, out Uri uri)
  {
    uri = null!;

    if (string.IsNullOrWhiteSpace(text) ||
        !(baseUri is null
          ? Uri.TryCreate(text, UriKind.Absolute, out var candidate)
          : Uri.TryCreate(baseUri, text, out candidate)) ||
        candidate.Scheme is not ("http" or "https") ||
        candidate.UserInfo.Length > 0)
    {
      return false;
    }

    uri = candidate;
    return true;
  }

  private async Task<List<(IdeNewsArticle Article, DateTimeOffset Published)>?> ReadFeedAsync(Uri feed, CancellationToken token)
  {
    try
    {
      using var request = new HttpRequestMessage(HttpMethod.Get, feed);
      request.Headers.UserAgent.ParseAdd(HttpAgent);

      using var response = await _client.SendAsync(request, token).ConfigureAwait(false);
      response.EnsureSuccessStatusCode();

      await using var stream = await response.Content.ReadAsStreamAsync(token).ConfigureAwait(false);

      using var reader = XmlReader.Create(stream, new XmlReaderSettings
      {
        Async = true,
        DtdProcessing = DtdProcessing.Prohibit,
        XmlResolver = null,
        MaxCharactersInDocument = FeedSizeLimit,
      });

      var document = await XDocument.LoadAsync(reader, LoadOptions.None, token).ConfigureAwait(false);
      var baseUri = response.RequestMessage?.RequestUri ?? feed;
      var articles = new List<(IdeNewsArticle, DateTimeOffset)>();

      if (document.Root is { } root && root.Name.LocalName == "rss" && root.Element(root.Name.Namespace + "channel") is { } channel)
      {
        var ns = root.Name.Namespace;
        foreach (var item in channel.Elements(ns + "item"))
          Add(item.Element(ns + "title")?.Value, item.Element(ns + "link")?.Value, item.Element(ns + "pubDate")?.Value);
      }
      else if (document.Root is { } atomFeed && atomFeed.Name == Atom + "feed")
      {
        foreach (var entry in atomFeed.Elements(Atom + "entry"))
          foreach (var link in entry.Elements(Atom + "link"))
            if ((string?)link.Attribute("rel") is null or "alternate")
            {
              Add(
                entry.Element(Atom + "title")?.Value, (string?)link.Attribute("href"),
                (entry.Element(Atom + "published") ?? entry.Element(Atom + "updated"))?.Value);

              break;
            }
      }
      else
      {
        return null;
      }

      return articles;

      void Add(string? title, string? link, string? date)
      {
        var headline = title?.Trim();
        if (string.IsNullOrEmpty(headline) || !TryWebUri(baseUri, link?.Trim(), out var uri))
          return;

        DateTimeOffset.TryParse(date, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var published);
        articles.Add((new IdeNewsArticle(headline, uri), published));
      }
    }
    catch (Exception ex) when (!token.IsCancellationRequested &&
      ex is HttpRequestException or IOException or OperationCanceledException or XmlException)
    {
      return null;
    }
  }
}
