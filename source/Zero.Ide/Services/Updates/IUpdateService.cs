// Copyright Xeno Innovations, Inc. 2026
// See the LICENSE file in the project root for more information.

using System.Threading.Tasks;

namespace Zero.Ide.Services.Updates;

/// <summary>Discovers, verifies and starts IDE updates.</summary>
public interface IUpdateService
{
  /// <summary>Gets the installed IDE version used for update comparisons.</summary>
  string CurrentVersion { get; }

  /// <summary>Gets whether this host supports installation from the IDE.</summary>
  bool IsSupported { get; }

  /// <summary>Checks for a newer IDE installer in the selected release channel.</summary>
  /// <param name="includePrereleases">Whether to consider published prereleases as well as stable releases.</param>
  /// <returns>The available update, or null when the installed version is current.</returns>
  Task<IdeUpdate?> CheckAsync(bool includePrereleases = false);

  /// <summary>Downloads the selected installer and verifies its contents before use.</summary>
  /// <param name="update">Published installer metadata and expected checksums.</param>
  /// <returns>The verified local installer and its expected digest.</returns>
  Task<DownloadedUpdate> DownloadAsync(IdeUpdate update);

  /// <summary>Verifies the downloaded installer again and requests its launch.</summary>
  /// <param name="update">The verified installer to launch.</param>
  void LaunchInstaller(DownloadedUpdate update);
}
