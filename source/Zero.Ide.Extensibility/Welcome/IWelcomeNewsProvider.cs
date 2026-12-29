// Copyright Xeno Innovations, Inc. 2026
// See the LICENSE file in the project root for more information.

using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace Zero.Ide.Extensibility.Welcome;

/// <summary>Supplies articles to the Welcome Page news column.</summary>
public interface IWelcomeNewsProvider
{
  /// <summary>Gets the settings section used to configure this news provider.</summary>
  string OptionsKey { get; }

  /// <summary>Loads the articles for the Welcome Page.</summary>
  /// <param name="settings">Saved values for the provider's options section.</param>
  /// <param name="cancellationToken">Cancels the news request.</param>
  /// <returns>A task yielding the articles and whether any feed was unavailable.</returns>
  Task<IdeWelcomeNews> ReadNewsAsync(IReadOnlyDictionary<string, string> settings, CancellationToken cancellationToken);
}
