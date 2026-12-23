// Copyright Xeno Innovations, Inc. 2026
// See the LICENSE file in the project root for more information.

using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace Zero.Ide.Extensibility;

/// <summary>Supplies articles to the Welcome Page news column.</summary>
public interface IWelcomeNewsProvider
{
  string OptionsKey { get; }

  Task<IdeWelcomeNews> ReadNewsAsync(IReadOnlyDictionary<string, string> settings, CancellationToken cancellationToken);
}

/// <summary>The articles and whether any configured source could not be loaded.</summary>
public sealed record IdeWelcomeNews(IReadOnlyList<IdeNewsArticle> Articles, bool HasUnavailableFeed = false);

/// <summary>A headline and its destination in the browser.</summary>
public sealed record IdeNewsArticle(string Title, Uri Link);
