// Copyright Xeno Innovations, Inc. 2026
// See the LICENSE file in the project root for more information.

using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using Lite.Addins;
using Lite.Addins.Description;
using Lite.Addins.Setup;

namespace Zero.Ide.Addins;

/// <summary>Manages the IDE's add-in packages and repository cache.</summary>
public sealed class AddinManagement : IDisposable
{
  private const string ZeroLanguageId = "Zero.Ide.Addins.ZeroLanguage";
  private const string DefaultRepositoryTitle = "Zero IDE Extensions Repository";
  private const string MainRepositoryFile = $"main{RepositoryExt}";
  private const string RepositoryExt = ".mrep";
  /// <summary>Names the feed property holding the approved digest of the entire archive.</summary>
  internal const string PackageSha256 = "PackageSha256";
  private const string HexDigits = "0123456789abcdefABCDEF";
  private const string RepositoryUrlRoot = "https://suesslabs.github.io/Zero";
  private static readonly Uri OfficialStore = new(RepositoryUrlRoot + "/");

  private static readonly HttpClient Downloads = new();
  private readonly AddinRegistry _registry;
  private readonly SetupService _setup;

  internal AddinManagement(AddinRegistry registry)
  {
    _registry = registry;
    _setup = new SetupService(registry);
    InitializeRepositories();
  }

  public void Dispose() => _registry.Dispose();

  public Task InstallAsync(AddinManagerEntry entry) => InstallAsync(entry.RepositoryEntry!, null);

  public Task InstallFileAsync(string path) => InstallAsync(null, path);

  public AddinManagerSnapshot Read(string? galleryRepository = null)
  {
    var repositories = ReadRepositories();
    if (!Array.Exists(repositories, repository => repository.Enabled && repository.Url == galleryRepository))
      galleryRepository = null;

    var entries = new List<AddinManagerEntry>();
    var installedIds = new HashSet<string>();
    var updateIds = new HashSet<string>();

    foreach (var root in _registry.GetAddinRoots())
      installedIds.Add(Addin.GetIdName(root.Id));

    foreach (var addin in _registry.GetAddins())
    {
      var id = Addin.GetIdName(addin.Id);
      installedIds.Add(id);

      if (addin.Description.IsHidden)
        continue;

      var canUninstall = CanUninstall(addin);
      if (canUninstall)
        updateIds.Add(id);

      entries.Add(new AddinManagerEntry(SetupService.GetAddinHeader(addin), addin)
      {
        CanToggle = addin.Description.CanDisable && id != ZeroLanguageId,
        CanUninstall = canUninstall,
      });
    }

    SortByName(entries);
    return new AddinManagerSnapshot(
      entries,
      ReadRepositoryEntries(
        _setup.Repositories.GetAvailableUpdates(),
        entry => updateIds.Contains(Addin.GetIdName(entry.Addin.Id))),
      ReadRepositoryEntries(
        _setup.Repositories.GetAvailableAddins(galleryRepository),
        entry => !installedIds.Contains(Addin.GetIdName(entry.Addin.Id))),
      repositories);
  }

  public AddinRepository[] ReadRepositories() => Array.ConvertAll(
    _setup.Repositories.GetRepositories(),
    repository => new AddinRepository(repository.Title, repository.Url, repository.Enabled));

  public string? RefreshRepositories(string? address = null)
  {
    var progress = new OperationStatus();
    if (address is null)
      _setup.Repositories.UpdateAllRepositories(progress);
    else
      _setup.Repositories.UpdateRepository(progress, address);

    return progress.ErrorMessage;
  }

  public void RemoveRepository(string address) => _setup.Repositories.RemoveRepository(address);

  public void SaveRepository(string? existingUrl, string title, string address)
  {
    title = title.Trim();
    if (title.Length == 0)
      throw new ArgumentException("Enter a repository title.");

    if (!Uri.TryCreate(address.Trim(), UriKind.Absolute, out var url) ||
        !(url.Scheme is "http" or "https" || url.IsFile) || url.Query.Length != 0 || url.Fragment.Length != 0)
      throw new ArgumentException("Enter an HTTP, HTTPS, or file URL for a Lite.Addins repository.");

    var repositoryUrl = url.AbsolutePath.EndsWith(RepositoryExt, StringComparison.Ordinal)
      ? url.AbsoluteUri
      : new Uri(url.AbsoluteUri.TrimEnd('/') + "/" + MainRepositoryFile).AbsoluteUri;

    var existing = Array.Find(_setup.Repositories.GetRepositories(), repository => repository.Url == existingUrl);
    if (existingUrl is not null && existing is null)
      throw new InvalidOperationException("The repository no longer exists.");

    if (repositoryUrl != existingUrl && _setup.Repositories.ContainsRepository(repositoryUrl))
      throw new InvalidOperationException("A repository with this URL already exists.");

    StoreRepository(title, repositoryUrl, existing?.Enabled ?? true);
    if (existingUrl is not null && existingUrl != repositoryUrl)
      RemoveRepository(existingUrl);
  }

  public void SetEnabled(AddinManagerEntry entry, bool enabled)
  {
    if (!entry.CanToggle)
      throw new InvalidOperationException("This add-in is required by Zero IDE.");

    if (enabled)
      _registry.EnableAddin(entry.Id);
    else
      _registry.DisableAddin(entry.Id);

    if (_registry.IsAddinEnabled(entry.Id) != enabled)
      throw new InvalidOperationException("The add-in's enabled state could not be changed.");
  }

  public void SetRepositoryEnabled(string address, bool enabled) => _setup.Repositories.SetRepositoryEnabled(address, enabled);

  public void Uninstall(AddinManagerEntry entry)
  {
    var addin = _registry.GetAddin(entry.Id, true);
    if (addin is null || !CanUninstall(addin))
      throw new InvalidOperationException("This add-in cannot be uninstalled.");

    var dependents = _setup.GetDependentAddins(Addin.GetIdName(addin.Id), true);
    if (dependents.Length > 0)
      throw new InvalidOperationException(
        $"Uninstall these dependent add-ins first: {string.Join(", ", Array.ConvertAll(dependents, dependent => dependent.Name))}.");

    ValidateInstalledPaths(addin);
    var progress = new OperationStatus();
    _setup.Uninstall(progress, addin.Id);
    progress.ThrowIfFailed();
  }

  private static bool IsChildPath(string directory, string path)
  {
    var relative = Path.GetRelativePath(directory, path);
    return relative is not ("." or "..") && !Path.IsPathRooted(relative) &&
      !relative.StartsWith(".." + Path.DirectorySeparatorChar, StringComparison.Ordinal);
  }

  private static void SortByName(List<AddinManagerEntry> entries) =>
    entries.Sort((left, right) => StringComparer.CurrentCultureIgnoreCase.Compare(left.Name, right.Name));

  private static void ValidateInstalledPaths(Addin addin)
  {
    var directory = Path.GetDirectoryName(addin.AddinFile)!;
    var description = addin.Description;
    foreach (var path in description.AllFiles)
    {
      if (path is null || !IsChildPath(directory, Path.Combine(directory, path.Replace('\\', Path.DirectorySeparatorChar))))
        throw new InvalidDataException("The installed add-in references files outside its package directory.");
    }

    foreach (var property in description.Properties)
    {
      if (property?.Value is not { Length: > 0 } value)
        continue;

      var candidate = Path.Combine(directory, value);
      if (File.Exists(candidate) && !IsChildPath(directory, candidate))
        throw new InvalidDataException("The installed add-in references files outside its package directory.");
    }
  }

  private bool CanUninstall(Addin? addin) => addin is not null && addin.Description.CanUninstall &&
    Addin.GetIdName(addin.Id) != ZeroLanguageId && IsChildPath(_setup.InstallDirectory, addin.AddinFile);

  private void InitializeRepositories()
  {
    var host = Array.Find(_registry.GetAddinRoots(), root => Addin.GetIdName(root.Id) == "Zero.Ide");
    var compatibility = host?.Version ?? "1.0";
    var marker = Path.Combine(_registry.RegistryPath, "default-repositories-v1");
    // The original marker was empty. Keep removed channels removed on upgrades.
    var previous = File.Exists(marker) ? File.ReadAllText(marker) : null;
    if (previous == compatibility)
      return;

    void Configure(string channel, string title, bool enabled)
    {
      var url = $"{RepositoryUrlRoot}/{channel}/win64/{compatibility}/{MainRepositoryFile}";
      var old = previous == ""
        ? Array.Find(ReadRepositories(), repository =>
            repository.Url.StartsWith($"https://addins.suesslabs.com/{channel}/win64/0.5.0/", StringComparison.Ordinal))
        : Array.Find(ReadRepositories(), repository =>
            repository.Url == $"{RepositoryUrlRoot}/{channel}/win64/{previous}/{MainRepositoryFile}");
      if (previous is not null && old is null)
        return;

      if (!_setup.Repositories.ContainsRepository(url))
        StoreRepository(old?.Title ?? title, url, old?.Enabled ?? enabled);
      if (old is not null)
        RemoveRepository(old.Url);
    }

    Configure("Stable", DefaultRepositoryTitle, true);
    Configure("Beta", DefaultRepositoryTitle + " (Beta)", true);
    Configure("Alpha", DefaultRepositoryTitle + " (Alpha)", false);
    File.WriteAllText(marker, compatibility);
  }

  private async Task InstallAsync(IAddinRepositoryEntry? entry, string? sourcePath)
  {
    using var staging = new PackageStaging();
    var progress = new OperationStatus();
    var packages = new PackageCollection();
    var local = sourcePath is null ? null : await staging.StageAsync(new Uri(Path.GetFullPath(sourcePath)));
    packages.Add(local?.Package ?? Package.FromRepository(entry!));
    var requested = local?.Header ?? entry!.Addin;
    if (!IsCompatibleWithIde(requested))
      throw new InvalidOperationException("The package targets an incompatible version of the Zero IDE add-in API.");

    if (!_setup.ResolveDependencies(progress, packages, out _, out var unresolved))
    {
      var names = new List<string>();
      foreach (Dependency dependency in unresolved)
        names.Add(dependency.Name);
      throw new InvalidOperationException($"Unable to resolve add-in dependencies: {string.Join(", ", names)}.");
    }

    var available = _setup.Repositories.GetAvailableAddins();
    var verified = new List<StagedPackage>();

    // <summary>Stage and verify the selected add-in and every resolved dependency before installing anything.</summary>
    foreach (Package package in packages)
    {
      if (local is not null && ReferenceEquals(package, local.Package))
      {
        verified.Add(local);
        continue;
      }

      var repositoryEntry = entry is not null && ReferenceEquals(package, packages[0])
        ? entry
        : Array.Find(available, candidate => Package.FromRepository(candidate).Equals(package));
      if (repositoryEntry is null)
        throw new InvalidOperationException($"No repository package was found for {package.Name}.");

      var repositoryUri = new Uri(repositoryEntry.RepositoryUrl);
      var packageUri = new Uri(repositoryUri, repositoryEntry.Url);
      if (!(packageUri.Scheme is "http" or "https" || (repositoryUri.IsFile && packageUri.IsFile)))
        throw new InvalidOperationException("The repository returned an unsupported package URL.");

      var expected = ReadPackageChecksum(repositoryUri, packageUri, repositoryEntry.Addin);
      var downloaded = await staging.StageAsync(packageUri, expected);
      if (!downloaded.Package.Equals(package))
        throw new InvalidDataException("The package identity differs from its repository entry.");
      if (!IsCompatibleWithIde(downloaded.Header))
        throw new InvalidDataException("The downloaded package targets an incompatible version of the Zero IDE add-in API.");

      verified.Add(downloaded);
    }

    var staged = new PackageCollection();
    foreach (var verifiedPackage in verified)
      staged.Add(verifiedPackage.Package);

    if (!_setup.ResolveDependencies(progress, staged, out var replacements, out _) || staged.Count != verified.Count)
      throw new InvalidDataException("The downloaded packages have different dependencies from the repository entries.");

    var upgradeIds = new HashSet<string>();
    foreach (var package in verified)
    {
      var id = Addin.GetIdName(package.Header.Id);
      if (Array.Exists(_registry.GetAddinRoots(), root => Addin.GetIdName(root.Id) == id))
        throw new InvalidOperationException("An add-in package cannot replace the Zero IDE host.");

      var existing = _registry.GetAddin(id);
      if (existing is null)
        continue;

      if (Addin.CompareVersions(existing.Version, package.Header.Version) <= 0)
        throw new InvalidOperationException($"An equal or newer version of {existing.Name} is already installed.");

      upgradeIds.Add(existing.Id);
    }

    var installed = _registry.GetAddins();
    foreach (Package replacement in replacements)
    {
      var candidates = Array.FindAll(installed, addin => $"{addin.Name} v{addin.Version}" == replacement.Name);
      if (candidates.Length != 1 || !CanUninstall(candidates[0]) || !upgradeIds.Contains(candidates[0].Id))
        throw new InvalidOperationException($"Installing this package would remove {replacement.Name}.");

      ValidateInstalledPaths(candidates[0]);
    }

    var result = _setup.Install(progress, staged);
    progress.ThrowIfFailed();
    if (!result)
      throw new InvalidOperationException("The add-in installation failed.");
  }

  /// <summary>Requires HTTPS and a checksum for official feeds and validates any digest supplied by a custom feed.</summary>
  /// <returns>The expected SHA-256 value, or null for a legacy third-party entry without a digest.</returns>
  internal static string? ReadPackageChecksum(Uri repository, Uri package, IAddinHeader header)
  {
    var official = repository.Host.Equals(OfficialStore.Host, StringComparison.OrdinalIgnoreCase) &&
      repository.AbsolutePath.StartsWith(OfficialStore.AbsolutePath, StringComparison.OrdinalIgnoreCase);
    if (official && (repository.Scheme != Uri.UriSchemeHttps || package.Scheme != Uri.UriSchemeHttps))
      throw new InvalidDataException("Zero store feeds and packages must use HTTPS.");

    string? digest = null;

    // <summary>Reject ambiguous or localized checksums before downloading package data.</summary>
    foreach (var property in header.Properties)
    {
      if (property.Name != PackageSha256)
        continue;

      if (digest != null || !string.IsNullOrEmpty(property.Locale) ||
          property.Value is not { Length: SHA256.HashSizeInBytes * 2 } value || value.AsSpan().ContainsAnyExcept(HexDigits))
        throw new InvalidDataException($"Invalid SHA-256 metadata for {header.Id}.");

      digest = value;
    }

    if (official && digest == null)
      throw new InvalidDataException($"Missing SHA-256 checksum for {header.Id}. Refresh the store and try again.");

    return digest;
  }

  private bool IsCompatibleWithIde(IAddinHeader header)
  {
    var host = Array.Find(_registry.GetAddinRoots(), root => Addin.GetIdName(root.Id) == "Zero.Ide");
    foreach (Dependency dependency in header.Dependencies)
    {
      if (dependency is AddinDependency addin && Addin.GetFullId(header.Namespace, addin.AddinId, null) == "Zero.Ide" &&
          host?.SupportsVersion(addin.Version) != true)
      {
        return false;
      }
    }

    return true;
  }

  private AddinManagerEntry[] ReadRepositoryEntries(
    IAddinRepositoryEntry[] entries, Func<IAddinRepositoryEntry, bool> include)
  {
    var latest = new Dictionary<string, IAddinRepositoryEntry>();
    foreach (var entry in entries)
    {
      if (!include(entry) || !IsCompatibleWithIde(entry.Addin))
        continue;

      var id = Addin.GetIdName(entry.Addin.Id);
      if (!latest.TryGetValue(id, out var previous) || Addin.CompareVersions(previous.Addin.Version, entry.Addin.Version) > 0)
        latest[id] = entry;
    }

    var results = new List<AddinManagerEntry>(latest.Count);
    foreach (var entry in latest.Values)
      results.Add(new AddinManagerEntry(entry.Addin, repositoryEntry: entry));

    SortByName(results);
    return results.ToArray();
  }

  private void StoreRepository(string title, string url, bool enabled)
  {
    var progress = new OperationStatus();
    var repository = _setup.Repositories.RegisterRepository(progress, url, false);
    progress.ThrowIfFailed();
    repository.Name = title;
    SetRepositoryEnabled(url, enabled);
  }

  private sealed record StagedPackage(Package Package, IAddinHeader Header);

  private sealed class OperationStatus : IProgressStatus
  {
    private readonly List<string> _errors = [];

    public string? ErrorMessage => _errors.Count > 0 ? string.Join(Environment.NewLine, _errors) : null;

    public bool IsCanceled { get; private set; }

    public int LogLevel => 0;

    public void Cancel() => IsCanceled = true;

    public void Log(string message)
    {
    }

    public void ReportError(string? message, Exception? exception) =>
      _errors.Add($"{message} {exception?.Message}".Trim());

    public void ReportWarning(string message) => System.Diagnostics.Trace.TraceWarning(message);

    public void SetMessage(string message)
    {
    }

    public void SetProgress(double progress)
    {
    }

    public void ThrowIfFailed()
    {
      if (ErrorMessage is { } error)
        throw new InvalidOperationException(error);
    }
  }

  private sealed class PackageStaging : IDisposable
  {
    private readonly DirectoryInfo _directory = Directory.CreateTempSubdirectory("zero-addins-");

    public void Dispose() => _directory.Delete(true);

    /// <summary>Downloads a private copy and checks the feed digest before parsing any archive entries.</summary>
    public async Task<StagedPackage> StageAsync(Uri uri, string? expectedSha256 = null)
    {
      var file = Path.Combine(_directory.FullName, $"{Guid.NewGuid():N}.mpack");
      await using (var input = uri.IsFile ? File.OpenRead(uri.LocalPath) : await Downloads.GetStreamAsync(uri))
      await using (var output = File.Create(file))
        await input.CopyToAsync(output);

      if (expectedSha256 != null)
      {
        await using var stream = File.OpenRead(file);
        var digest = await SHA256.HashDataAsync(stream);
        if (!Convert.ToHexString(digest).Equals(expectedSha256, StringComparison.OrdinalIgnoreCase))
          throw new InvalidDataException($"SHA-256 checksum mismatch for {uri.GetLeftPart(UriPartial.Path)}.");
      }

      using (var archive = ZipFile.OpenRead(file))
      {
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var entry in archive.Entries)
        {
          var name = entry.FullName.Replace('\\', '/');
          if (Array.Exists(name.Split('/'), part => part is "" or "." or ".." ||
              part.EndsWith('.') ||
              part.EndsWith(' ') ||
              part.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 ||
              part.Contains(':')) ||
              !names.Add(name))
          {
            throw new InvalidDataException("The add-in package contains an invalid file path.");
          }
        }
      }

      var header = SetupService.ReadAddinHeader(file);
      if (!Regex.IsMatch(header.Id, @"\A[A-Za-z0-9_.-]+,[0-9]+(?:\.[0-9]+)*\z"))
        throw new InvalidDataException("The package has an invalid add-in identifier or version.");

      return new StagedPackage(Package.FromFile(file), header);
    }
  }
}

public sealed record AddinManagerSnapshot(
  IReadOnlyList<AddinManagerEntry> Installed, IReadOnlyList<AddinManagerEntry> Updates,
  IReadOnlyList<AddinManagerEntry> Gallery, IReadOnlyList<AddinRepository> Repositories);

public sealed record AddinRepository(string Title, string Url, bool Enabled);

public sealed class AddinManagerEntry
{
  private readonly IAddinHeader _header;

  internal AddinManagerEntry(IAddinHeader header, Addin? installed = null, IAddinRepositoryEntry? repositoryEntry = null)
  {
    _header = header;
    RepositoryEntry = repositoryEntry;
    Enabled = installed?.Enabled ?? false;
    IsInstalled = installed is not null;
    Source = repositoryEntry?.RepositoryUrl ?? (installed!.IsUserAddin ? "User package" : "Bundled with Zero IDE");
  }

  public string Author => _header.Author;
  public bool CanToggle { get; init; }
  public bool CanUninstall { get; init; }
  public string Category => string.IsNullOrWhiteSpace(_header.Category) ? "General" : _header.Category;
  public string Description => _header.Description;
  public bool Enabled { get; }
  public string Id => _header.Id;
  public bool IsInstalled { get; }
  public string Name => _header.Name;
  public string Source { get; }
  public string Version => _header.Version;
  internal IAddinRepositoryEntry? RepositoryEntry { get; }
}
