// Copyright Xeno Innovations, Inc. 2026
// See the LICENSE file in the project root for more information.

using System;
using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace Zero.Ide.Services.Updates;

/// <summary>Finds Windows IDE releases and verifies installer downloads before launch.</summary>
public sealed partial class UpdateService : IUpdateService
{
  /// <summary>Expected repository path prefix for release assets.</summary>
  private const string AssetPrefix = "/SuessLabs/Zero.Ide/releases/download/";

  /// <summary>File name pattern for a versioned Windows x64 installer.</summary>
  private const string InstallerWindowsRegex = @"^Zero\.IDE-(\d+\.\d+\.\d+(?:\.\d+)?)-win-x64-Setup\.exe$";

  /// <summary>Release asset field containing the browser download address.</summary>
  private const string JsonPropertyBrowserDownloadUrl = "browser_download_url";

  /// <summary>Release asset field containing the published digest.</summary>
  private const string JsonPropertyDigest = "digest";

  /// <summary>Release asset field containing the file name.</summary>
  private const string JsonPropertyName = "name";

  /// <summary>Release asset field containing the size in bytes.</summary>
  private const string JsonPropertySize = "size";

  /// <summary>Release field indicating an unpublished draft.</summary>
  private const string ReleaseBuildDraft = "draft";

  /// <summary>API suffix for the latest stable release.</summary>
  private const string ReleaseBuildLatest = "/latest";

  /// <summary>Release field identifying prereleases.</summary>
  private const string ReleaseBuildPrerelease = "prerelease";

  /// <summary>Number of releases requested per API page.</summary>
  private const int ReleasePageSize = 100;

  /// <summary>GitHub API endpoint for this repository's releases.</summary>
  private const string ReleasesUri = "https://api.github.com/repos/SuessLabs/Zero.Ide/releases";

  private static readonly HttpClient Client = new() { Timeout = TimeSpan.FromMinutes(5) };
  private static readonly Regex InstallerName = RegexIdeLatestRelease();
  private readonly HttpClient _client;
  private readonly string _downloadDirectory;

  /// <summary>Uses the running IDE version and shared HTTP client for update checks.</summary>
  public UpdateService() : this(Client, typeof(App).Assembly
    .GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion.Split('+')[0]
    ?? typeof(App).Assembly.GetName().Version!.ToString())
  {
  }

  /// <summary>Configures update checks and the installer download location.</summary>
  /// <param name="client">HTTP client used for release metadata and downloads.</param>
  /// <param name="currentVersion">Version of the running IDE.</param>
  /// <param name="downloadDirectory">Optional directory for verified installer files.</param>
  public UpdateService(HttpClient client, string currentVersion, string? downloadDirectory = null)
  {
    _client = client;
    CurrentVersion = currentVersion;
    _downloadDirectory = downloadDirectory ?? Path.Combine(Path.GetTempPath(), "SuessLabs", "Zero", "Updates");
  }

  /// <summary>Gets the current version.</summary>
  public string CurrentVersion { get; }

  /// <summary>Gets a value indicating whether the current environment is Windows running on an x64 process architecture.</summary>
  public bool IsSupported => OperatingSystem.IsWindows() && RuntimeInformation.ProcessArchitecture == Architecture.X64;

  /// <inheritdoc />
  public async Task<IdeUpdate?> CheckAsync(bool includePrereleases = false)
  {
    using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(15));
    IdeUpdate? latest;
    var isPrerelease = false;

    if (includePrereleases)
    {
      // Find the latest release OR prerelease
      (latest, isPrerelease) = await FindLatestPublishedUpdateAsync(timeout.Token);
    }
    else
    {
      // Find the latest release ONLY
      using var document = await ReadReleasesAsync(ReleasesUri + ReleaseBuildLatest, timeout.Token);
      var release = document.RootElement;

      if (release.GetProperty(ReleaseBuildDraft).GetBoolean() ||
          release.GetProperty(ReleaseBuildPrerelease).GetBoolean())
      {
        throw new InvalidOperationException("No stable update release is available.");
      }

      latest = ReadInstaller(release);
    }

    if (latest is null)
      throw new InvalidOperationException("No eligible release includes a Windows IDE installer yet.");

    var current = ParseVersion(CurrentVersion.Split('+')[0].Split('-')[0]);
    var latestVersion = ParseVersion(latest.Version);

    if (latestVersion < current ||
        (latestVersion == current && (isPrerelease || !CurrentVersion.Contains('-'))))
      return null;

    return latest;
  }

  /// <inheritdoc />
  public async Task<DownloadedUpdate> DownloadAsync(IdeUpdate update)
  {
    if (!InstallerName.IsMatch(update.AssetName) ||
        !IsReleaseAsset(update.InstallerUri) ||
        Uri.UnescapeDataString(update.InstallerUri.Segments[^1]) != update.AssetName ||
        update.Size is <= 0 or > 0x4000_0000)
    {
      throw new InvalidDataException("The update installer metadata is invalid.");
    }

    using var timeout = new CancellationTokenSource(TimeSpan.FromMinutes(5));
    var expected = update.Sha256;

    if (expected is null)
    {
      if (update.ChecksumsUri is null ||
          !IsReleaseAsset(update.ChecksumsUri) ||
          new Uri(update.ChecksumsUri, ".") != new Uri(update.InstallerUri, "."))
      {
        throw new InvalidDataException("This release has no SHA-256 checksum for the installer.");
      }

      using var checksumTimeout = new CancellationTokenSource(TimeSpan.FromSeconds(15));

      var sums = await _client.GetStringAsync(update.ChecksumsUri, checksumTimeout.Token);
      var pattern = @"^([a-fA-F0-9]{64})[ \t]+\*?" + Regex.Escape(update.AssetName) + "$";

      int matches = 0;

      foreach (var line in sums.TrimStart('\uFEFF').Split('\n'))
      {
        var match = Regex.Match(line.TrimEnd('\r'), pattern);
        if (!match.Success)
          continue;

        matches++;
        expected = match.Groups[1].Value;
      }

      if (matches != 1)
        throw new InvalidDataException("The release checksum file does not identify this installer uniquely.");
    }

    if (expected is null || !RegexSha256().IsMatch(expected))
      throw new InvalidDataException("The installer checksum is invalid.");

    var directory = Directory.CreateDirectory(Path.Combine(_downloadDirectory, Guid.NewGuid().ToString("N")));
    var path = Path.Combine(directory.FullName, update.AssetName);

    try
    {
      using var response = await _client.GetAsync(update.InstallerUri, HttpCompletionOption.ResponseHeadersRead, timeout.Token);
      response.EnsureSuccessStatusCode();

      await using (var source = await response.Content.ReadAsStreamAsync(timeout.Token))
      await using (var destination = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None, 81920, true))

      using (var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256))
      {
        var buffer = new byte[81920];
        long length = 0;
        int read;

        while ((read = await source.ReadAsync(buffer, timeout.Token)) != 0)
        {
          length += read;
          if (length > update.Size)
            throw new InvalidDataException("The update download exceeds its published size.");

          hash.AppendData(buffer, 0, read);
          await destination.WriteAsync(buffer.AsMemory(0, read), timeout.Token);
        }

        if (length != update.Size ||
            !Convert.ToHexString(hash.GetHashAndReset())
              .Equals(expected, StringComparison.OrdinalIgnoreCase))
        {
          throw new InvalidDataException("The installer download failed SHA-256 verification. It will not be run.");
        }
      }

      return new DownloadedUpdate(path, expected);
    }
    catch
    {
      File.Delete(path);
      directory.Delete();
      throw;
    }
  }

  /// <inheritdoc />
  public void LaunchInstaller(DownloadedUpdate update)
  {
    if (!IsSupported)
      throw new PlatformNotSupportedException("IDE updates currently require Windows x64.");

    using (var stream = File.OpenRead(update.Path))
      if (!Convert.ToHexString(SHA256.HashData(stream)).Equals(update.Sha256, StringComparison.OrdinalIgnoreCase))
        throw new InvalidDataException("The downloaded installer changed after verification. Check for updates again.");

    using var process = Process.Start(CreateInstallerStartInfo(update.Path, AppContext.BaseDirectory, Environment.ProcessId))
      ?? throw new InvalidOperationException("The update installer could not be started.");
  }

  /// <summary>Builds the elevated installer command for the running IDE.</summary>
  /// <param name="path">Local installer executable.</param>
  /// <param name="ideDirectory">Directory containing the running IDE.</param>
  /// <param name="processId">IDE process the installer must wait for.</param>
  /// <returns>The launch settings that tell the installer which process to wait for.</returns>
  internal static ProcessStartInfo CreateInstallerStartInfo(string path, string ideDirectory, int processId)
  {
    var arguments = $"/WAITPID={processId}";
    var directory = Path.TrimEndingDirectorySeparator(Path.GetFullPath(ideDirectory));
    if (Path.GetFileName(directory).Equals("ide", StringComparison.OrdinalIgnoreCase))
      arguments += $" /D={Path.GetDirectoryName(directory)}"; // NSIS /D must be unquoted and last.

    return new ProcessStartInfo(Path.GetFullPath(path)) { UseShellExecute = true, Verb = "runas", Arguments = arguments };
  }

  /// <summary>Checks the scheme, host and repository path of a release asset.</summary>
  /// <param name="uri">Candidate release download address.</param>
  /// <returns>True if the address is an accepted release download.</returns>
  private static bool IsReleaseAsset(Uri uri) => uri.Scheme == "https" && uri.Host == "github.com" && uri.IsDefaultPort &&
        uri.UserInfo.Length == 0 && uri.AbsolutePath.StartsWith(AssetPrefix, StringComparison.Ordinal);

  /// <summary>Parses an IDE release version and rejects invalid input.</summary>
  /// <param name="value">Version text to parse.</param>
  /// <returns>A four-component version.</returns>
  /// <exception cref="InvalidDataException">The supplied text is not a supported IDE version.</exception>
  private static Version ParseVersion(string value) => TryVersion(value, out var version) ? version : throw new InvalidDataException("Invalid IDE version.");

  /// <summary>Finds the highest eligible Windows installer in one release and associates its checksums.</summary>
  /// <param name="release">The GitHub release whose assets are being inspected.</param>
  /// <returns>The installer from this release, or null when the release does not include one.</returns>
  private static IdeUpdate? ReadInstaller(JsonElement release)
  {
    IdeUpdate? latest = null;
    Uri? checksums = null;

    foreach (var asset in release.GetProperty("assets").EnumerateArray())
    {
      if (asset.GetProperty("state").GetString() != "uploaded")
        continue;

      var name = asset.GetProperty(JsonPropertyName).GetString() ?? "";
      var size = asset.GetProperty(JsonPropertySize).GetInt64();

      if (!Uri.TryCreate(asset.GetProperty(JsonPropertyBrowserDownloadUrl).GetString(), UriKind.Absolute, out var uri) || !IsReleaseAsset(uri))
        continue;

      if (Uri.UnescapeDataString(uri.Segments[^1]) != name)
        continue;

      if (name == "SHA256SUMS" && size is > 0 and <= 0x10_0000)
        checksums = uri;

      var match = InstallerName.Match(name);

      if (!match.Success || size is <= 0 or > 0x4000_0000 || !TryVersion(match.Groups[1].Value, out var version))
        continue;

      if (latest is not null && version <= ParseVersion(latest.Version))
        continue;

      // Extract the SHA-256 hash from the asset's "digest" property if it exists and is valid.
      string? hash = null;
      if (asset.TryGetProperty(JsonPropertyDigest, out var digest) &&
          digest.ValueKind == JsonValueKind.String)
      {
        string? digestValue = digest.GetString();
        if (digestValue is not null && RegexSha256Property().IsMatch(input: digestValue))
          hash = digestValue[7..];
      }

      latest = new IdeUpdate(match.Groups[1].Value, name, uri, size, hash, null);
    }

    if (latest is null)
      return null;

    // The checksum file must belong to the same tagged release as the installer.
    if (checksums is not null && new Uri(checksums, ".") != new Uri(latest.InstallerUri, "."))
      checksums = null;

    return latest with { ChecksumsUri = checksums };
  }

  /// <summary>Matches a Windows installer asset and captures its version.</summary>
  /// <returns>The compiled installer file name pattern.</returns>
  [GeneratedRegex(InstallerWindowsRegex, RegexOptions.CultureInvariant)]
  private static partial Regex RegexIdeLatestRelease();

  /// <summary>Matches an unprefixed SHA-256 digest.</summary>
  /// <returns>The pattern for 64 hexadecimal digits.</returns>
  [GeneratedRegex("^[a-fA-F0-9]{64}$")]
  private static partial Regex RegexSha256();

  /// <summary>Matches a SHA-256 digest from release metadata.</summary>
  /// <returns>The pattern for a digest with the <c>sha256:</c> prefix.</returns>
  [GeneratedRegex("^sha256:[a-fA-F0-9]{64}$")]
  private static partial Regex RegexSha256Property();

  /// <summary>Matches version numbers accepted by the updater.</summary>
  /// <returns>The pattern for three or four numeric components.</returns>
  [GeneratedRegex(@"^\d+\.\d+\.\d+(\.\d+)?$")]
  private static partial Regex RegexVersion();

  /// <summary>Parses a version and supplies a zero revision when omitted.</summary>
  /// <param name="value">Version text to parse.</param>
  /// <param name="version">Parsed version when the operation succeeds.</param>
  /// <returns>True when the input is a valid IDE version.</returns>
  private static bool TryVersion(string value, out Version version)
  {
    version = new Version();
    if (!RegexVersion().IsMatch(value))
      return false;

    return Version.TryParse(value.Split('.').Length == 3 ? value + ".0" : value, out version!);
  }

  /// <summary>Selects the highest installer version across published releases, preferring stable releases on ties.</summary>
  /// <param name="token">The cancellation token for the entire update check.</param>
  /// <returns>The latest installer and whether its release is a prerelease.</returns>
  private async Task<(IdeUpdate? Update, bool IsPrerelease)> FindLatestPublishedUpdateAsync(CancellationToken token)
  {
    IdeUpdate? latest = null;
    Version? latestVersion = null;
    var latestIsPrerelease = false;

    // There for be A LOT of pre-releases
    for (var page = 1; ; page++)
    {
      var address = FormattableString.Invariant($"{ReleasesUri}?per_page={ReleasePageSize}&page={page}");
      using var document = await ReadReleasesAsync(address, token);

      foreach (var release in document.RootElement.EnumerateArray())
      {
        if (release.GetProperty(ReleaseBuildDraft).GetBoolean() ||
            ReadInstaller(release) is not { } installer)
          continue;

        var version = ParseVersion(installer.Version);
        var isPrerelease = release.GetProperty(ReleaseBuildPrerelease).GetBoolean();

        if (latestVersion is not null &&
            (version < latestVersion ||
              (version == latestVersion && (!latestIsPrerelease || isPrerelease))))
        {
          continue;
        }

        latest = installer;
        latestVersion = version;
        latestIsPrerelease = isPrerelease;
      }

      if (document.RootElement.GetArrayLength() < ReleasePageSize)
        return (latest, latestIsPrerelease);
    }
  }

  /// <summary>Reads GitHub release metadata from the specified API endpoint.</summary>
  /// <param name="address">The GitHub Releases API request URL.</param>
  /// <param name="token">The cancellation token for the entire update check.</param>
  /// <returns>The release metadata document owned by the caller.</returns>
  private async Task<JsonDocument> ReadReleasesAsync(string address, CancellationToken token)
  {
    using var request = new HttpRequestMessage(HttpMethod.Get, address);

    request.Headers.UserAgent.ParseAdd("Zero-IDE-Update-Check");
    request.Headers.Accept.ParseAdd("application/vnd.github+json");

    using var response = await _client.SendAsync(request, token);
    response.EnsureSuccessStatusCode();

    return JsonDocument.Parse(await response.Content.ReadAsStringAsync(token));
  }
}
