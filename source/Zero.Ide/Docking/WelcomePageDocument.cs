// Copyright Xeno Innovations, Inc. 2026
// See the LICENSE file in the project root for more information.

using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Input;
using Dock.Model.Mvvm.Controls;
using Zero.Ide.Core.Services;
using Zero.Ide.Extensibility.Commands;
using Zero.Ide.Extensibility.Welcome;
using Zero.Ide.Services.Workspace;
using Zero.Ide.ViewModels;

namespace Zero.Ide.Docking;

/// <summary>Welcome Page document.</summary>
/// <param name="shell">Main window shell parent's ViewModel.</param>
/// <param name="page"><see cref="IdeWelcomePage"/>.</param>
/// <param name="newsProvider">The registered news provider, if available.</param>
internal sealed class WelcomePageDocument(MainWindowViewModel shell, IdeWelcomePage page, IWelcomeNewsProvider? newsProvider) : Document
{
  private IReadOnlyList<IdeNewsArticle> _articles = [];
  private string _newsStatus = "No news is good news...";

  public IReadOnlyList<IdeNewsArticle> Articles
  {
    get => _articles;
    private set => SetProperty(ref _articles, value);
  }

  public bool HasNewsProvider => NewsSettings is not null;

  public bool HasNewsStatus => NewsStatus.Length > 0;

  public ICommand NewProject => shell.CmdNewProject;

  public ICommand? NewsSettings { get; } = newsProvider is null
    ? null
    : shell.Commands.Find(IdeCommandId.ToolsOptions);

  public string? NewsSettingsKey => newsProvider?.OptionsKey;

  public string NewsStatus
  {
    get => _newsStatus;
    private set
    {
      if (SetProperty(ref _newsStatus, value))
        OnPropertyChanged(nameof(HasNewsStatus));
    }
  }

  public ICommand OpenProject => shell.CmdOpenProject;

  public ICommand OpenRecent => shell.CmdOpenRecentWorkspace;

  public IdeWelcomePage Page { get; } = page;

  public ReadOnlyObservableCollection<RecentWorkspace> Recent => shell.RecentWorkspaces.Items;

  internal ISettingsService? Settings => shell.SettingsService;

  /// <summary>Refreshes the article list and feed status when a news provider and settings are available.</summary>
  /// <param name="cancellationToken">Cancels the request before articles are published.</param>
  /// <returns>A task that completes when the refresh finishes or no provider or settings are available.</returns>
  internal async Task RefreshNewsAsync(CancellationToken cancellationToken)
  {
    var settings = Settings;
    if (newsProvider is null || settings is null)
      return;

    var result = await newsProvider.ReadNewsAsync(settings.ReadAddinOptions(newsProvider.OptionsKey), cancellationToken);
    cancellationToken.ThrowIfCancellationRequested();

    Articles = result.Articles;

    NewsStatus = result.HasUnavailableFeed
      ? "Some news feeds could not be loaded."
      : Articles.Count == 0 ? "No news is good news..." : string.Empty;
  }

  /// <summary>Clears the articles and displays a feed loading error.</summary>
  internal void ShowNewsError()
  {
    Articles = [];
    NewsStatus = "News feeds could not be loaded.";
  }
}
