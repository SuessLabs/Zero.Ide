// Copyright Xeno Innovations, Inc. 2026
// See the LICENSE file in the project root for more information.

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using Zero.Ide.Addins;

namespace Zero.Ide.Views;

public partial class AddinManagerWindow : Window
{
  private const string AllRepositories = "All repositories";
  private AddinManagement? _manager;
  private AddinManagerSnapshot _snapshot = new([], [], [], []);
  private bool _busy;
  private bool _checkedRepositories;

  public AddinManagerWindow() => InitializeComponent();

  internal AddinManagerWindow(AddinHost host)
    : this()
  {
    Opened += async (_, _) => await RunAsync("Reading installed add-ins…", () => _manager = host.OpenManagement());
  }

  protected override void OnClosing(WindowClosingEventArgs e)
  {
    base.OnClosing(e);
    e.Cancel |= _busy;
  }

  protected override void OnClosed(EventArgs e)
  {
    _manager?.Dispose();
    base.OnClosed(e);
  }

  private async void OnSectionChangedAsync(object? sender, SelectionChangedEventArgs e)
  {
    if (!ReferenceEquals(e.Source, Sections) || _manager is null)
      return;

    RepositoryEditor.IsVisible = false;
    RenderList(preserveSelection: false);
    if (Sections.SelectedIndex > 0 && !_checkedRepositories && _snapshot.Repositories.Count > 0)
      await RefreshAsync();
  }

  private void OnSearchChanged(object? sender, TextChangedEventArgs e)
  {
    if (_manager is not null)
      RenderList();
  }

  private void OnAddinSelected(object? sender, SelectionChangedEventArgs e) => RenderDetails();

  private string? SelectedRepository => Repositories.SelectedItem is string address && address != AllRepositories
    ? address : null;

  private async void OnRepositorySelectedAsync(object? sender, SelectionChangedEventArgs e)
  {
    RemoveSource.IsEnabled = SelectedRepository is not null;
    if (!_busy && _manager is not null)
      await RunAsync("Loading add-ins…", () => { });
  }

  private void OnShowRepositoryEditor(object? sender, RoutedEventArgs e)
  {
    RepositoryEditor.IsVisible = true;
    RepositoryAddress.Focus();
  }

  private void OnHideRepositoryEditor(object? sender, RoutedEventArgs e) => RepositoryEditor.IsVisible = false;

  private async void OnAddRepositoryAsync(object? sender, RoutedEventArgs e)
  {
    if (_manager is not { } manager)
      return;

    var address = RepositoryAddress.Text ?? string.Empty;
    if (await RunAsync("Reading repository…", () => manager.AddRepository(address)))
    {
      _checkedRepositories = true;
      RepositoryAddress.Clear();
      RepositoryEditor.IsVisible = false;
    }
  }

  private async void OnRemoveRepositoryAsync(object? sender, RoutedEventArgs e)
  {
    if (_manager is { } manager && SelectedRepository is { } address)
      await RunAsync("Removing repository…", () => manager.RemoveRepository(address));
  }

  private async void OnRefreshAsync(object? sender, RoutedEventArgs e) => await RefreshAsync();

  private async Task RefreshAsync()
  {
    if (_manager is not { } manager || _busy || _snapshot.Repositories.Count == 0)
      return;

    _checkedRepositories = true;
    await RunAsync("Checking repositories…", manager.RefreshRepositories);
  }

  private async void OnPrimaryActionAsync(object? sender, RoutedEventArgs e)
  {
    if (_manager is not { } manager || AddinsList.SelectedItem is not AddinManagerEntry entry)
      return;

    if (entry.IsInstalled)
      await RunAsync(entry.Enabled ? "Disabling add-in…" : "Enabling add-in…",
        () => manager.SetEnabled(entry, !entry.Enabled), changesAddins: true);
    else
      await RunAsync(Sections.SelectedIndex == 1 ? "Updating add-in…" : "Downloading and installing add-in…",
        () => manager.InstallAsync(entry), changesAddins: true);
  }

  private async void OnUninstallAsync(object? sender, RoutedEventArgs e)
  {
    if (_manager is { } manager && AddinsList.SelectedItem is AddinManagerEntry entry)
      await RunAsync("Uninstalling add-in…", () => manager.Uninstall(entry), changesAddins: true);
  }

  private async void OnInstallFileAsync(object? sender, RoutedEventArgs e)
  {
    if (_manager is not { } manager)
      return;

    try
    {
      var files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
      {
        Title = "Install add-in package",
        FileTypeFilter = [new FilePickerFileType("Add-in packages") { Patterns = ["*.mpack"] }],
      });

      if (files.Count > 0 && files[0].TryGetLocalPath() is { } path)
        await RunAsync("Installing add-in…", () => manager.InstallFileAsync(path), changesAddins: true);
    }
    catch (Exception exception)
    {
      ReportError(exception);
    }
  }

  private void OnClose(object? sender, RoutedEventArgs e) => Close();

  private Task<bool> RunAsync(string status, Action operation, bool changesAddins = false) =>
    RunAsync(status, () =>
    {
      operation();
      return Task.CompletedTask;
    }, changesAddins);

  private async Task<bool> RunAsync(string status, Func<Task> operation, bool changesAddins = false)
  {
    if (_busy)
      return false;

    SetBusy(true);
    Status.Text = status;
    var changed = false;
    try
    {
      await Task.Run(operation);
      changed = changesAddins;
      Status.Text = string.Empty;

      return true;
    }
    catch (Exception exception)
    {
      ReportError(exception);
      return false;
    }
    finally
    {
      try
      {
        if (_manager is { } manager)
        {
          var selectedRepository = SelectedRepository;
          _snapshot = await Task.Run(() => manager.Read(selectedRepository));

          var repositoryChoices = new List<string> { AllRepositories };
          repositoryChoices.AddRange(_snapshot.Repositories);
          Repositories.ItemsSource = repositoryChoices;
          Repositories.SelectedItem = selectedRepository is not null && repositoryChoices.Contains(selectedRepository)
            ? selectedRepository
            : AllRepositories;
        }

        RestartNotice.IsVisible |= changed;
        RenderList();
      }
      catch (Exception exception)
      {
        ReportError(exception);
      }
      finally
      {
        SetBusy(false);
      }
    }
  }

  private void SetBusy(bool busy)
  {
    _busy = busy;
    Navigation.IsEnabled = !busy;
    RepositoryBar.IsEnabled = !busy;
    RepositoryEditor.IsEnabled = !busy;
    Repositories.IsEnabled = !busy;
    RefreshButton.IsEnabled = !busy && _snapshot.Repositories.Count > 0;
    AddinsList.IsEnabled = !busy;
    Actions.IsEnabled = !busy;
    InstallFile.IsEnabled = !busy && _manager is not null;
    CloseButton.IsEnabled = !busy;
    Progress.IsVisible = busy;
  }

  private void ReportError(Exception exception)
  {
    Status.Text = exception.Message;
    Trace.TraceError(exception.ToString());
  }

  private void RenderList(bool preserveSelection = true)
  {
    var section = Sections.SelectedIndex;
    RepositoryBar.IsVisible = section == 2;
    Repositories.IsVisible = section == 2;
    RefreshButton.IsVisible = section > 0;
    ListHeading.IsVisible = section != 2;
    ListHeading.Text = section == 1 ? "Available updates" : "Installed add-ins";

    var source = section switch { 1 => _snapshot.Updates, 2 => _snapshot.Gallery, _ => _snapshot.Installed };
    var filter = Search.Text?.Trim();
    var selectedId = preserveSelection ? (AddinsList.SelectedItem as AddinManagerEntry)?.Id : null;
    var entries = new List<AddinManagerEntry>();

    AddinManagerEntry? selected = null;

    foreach (var entry in source)
    {
      if (!string.IsNullOrEmpty(filter) && !MatchesSearch(entry, filter))
        continue;

      entries.Add(entry);
      if (entry.Id == selectedId)
        selected = entry;
    }

    AddinsList.ItemsSource = entries;
    AddinsList.SelectedItem = selected;
    ResultCount.Text = entries.Count.ToString();
    EmptyList.IsVisible = entries.Count == 0;
    EmptyList.Text = source.Count > 0 ? "No add-ins match your search." : section switch
    {
      1 when _snapshot.Repositories.Count == 0 => "Add a repository in Gallery to check for updates.",
      2 when _snapshot.Repositories.Count == 0 => "Add a repository to browse add-ins.",
      1 => "No updates are available.",
      2 => "No new add-ins are available from your repositories.",
      _ => "No add-ins are installed.",
    };
    RenderDetails();
  }

  private static bool MatchesSearch(AddinManagerEntry entry, string filter)
  {
    foreach (var value in new[] { entry.Name, entry.Category, entry.Description, entry.Id, entry.Author })
    {
      if (value?.Contains(filter, StringComparison.OrdinalIgnoreCase) == true)
        return true;
    }

    return false;
  }

  private void RenderDetails()
  {
    var entry = AddinsList.SelectedItem as AddinManagerEntry;
    NoSelection.IsVisible = entry is null;
    Details.IsVisible = entry is not null;
    Actions.IsVisible = entry is not null;
    if (entry is null)
      return;

    AddinName.Text = entry.Name;

    AddinVersion.Text = entry.IsInstalled
      ? $"Version {entry.Version} · {(entry.Enabled ? "Enabled" : "Disabled")}"
      : $"Version {entry.Version}";

    AddinAuthor.Text = entry.Author;
    AddinAuthor.IsVisible = !string.IsNullOrWhiteSpace(entry.Author);
    AddinSource.Text = entry.Source;
    AddinDescription.Text = string.IsNullOrWhiteSpace(entry.Description) ? "No description provided." : entry.Description;

    PrimaryAction.IsVisible = !entry.IsInstalled || entry.CanToggle;
    PrimaryAction.Content = entry.IsInstalled
      ? (entry.Enabled ? "Disable" : "Enable") : (Sections.SelectedIndex == 1 ? "Update" : "Install");
    Uninstall.IsVisible = entry.CanUninstall;
  }
}
