// Copyright Xeno Innovations, Inc. 2026
// See the LICENSE file in the project root for more information.

using System.Collections.Generic;

namespace Zero.Ide.Extensibility.Welcome;

/// <summary>The articles and whether any configured source could not be loaded.</summary>
/// <param name="Articles">Articles to display in presentation order.</param>
/// <param name="HasUnavailableFeed">True if at least one feed could not be loaded.</param>
public sealed record IdeWelcomeNews(IReadOnlyList<IdeNewsArticle> Articles, bool HasUnavailableFeed = false);
