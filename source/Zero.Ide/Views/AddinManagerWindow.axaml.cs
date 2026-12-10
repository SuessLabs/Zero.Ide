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
  private static readonly object ManageRepositoriesAction = new();
  private bool _busy;
  private AddinManagement? _manager;
  private string? _selectedRepository;
  private AddinManagerSnapshot _snapshot = new([], [], [], []);

  public AddinManagerWindow() => InitializeComponent();

  internal AddinManagerWindow(AddinHost host)
    : this()
  {
    Opened += async (_, _) => await RunAsync("Reading installed add-ins…", () => _manager = host.OpenManagement());
  }

  protected override void OnClosed(EventArgs e)
  {
    _manager?.Dispose();
    base.OnClosed(e);
  }

  protected override void OnClosing(WindowClosingEventArgs e)
  {
    base.OnClosing(e);
    e.Cancel |= _busy;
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

  private static bool SameRepositories(IReadOnlyList<AddinRepository> previous, IReadOnlyList<AddinRepository> current)
  {
    if (previous.Count != current.Count)
      return false;

    for (var index = 0; index < previous.Count; index++)
    {
      if (previous[index] != current[index])
        return false;
    }

    return true;
  }

  private bool HasEnabledRepositories()
  {
    foreach (var repository in _snapshot.Repositories)
    {
      if (repository.Enabled)
        return true;
    }

    return false;
  }

  private void OnAddinSelected(object? sender, SelectionChangedEventArgs e) => RenderDetails();

  private void OnClose(object? sender, RoutedEventArgs e) => Close();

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

  private async void OnRefreshAsync(object? sender, RoutedEventArgs e) => await RefreshAsync();

  private async void OnRepositorySelectedAsync(object? sender, SelectionChangedEventArgs e)
  {
    if (_busy || _manager is not { } manager || Repositories.SelectedItem is not ComboBoxItem item)
      return;

    if (ReferenceEquals(item.Tag, ManageRepositoriesAction))
    {
      Repositories.IsDropDownOpen = false;
      Repositories.SelectedItem = e.RemovedItems.Count > 0 ? e.RemovedItems[0] : Repositories.Items[0];
      await new ExtensionRepositoryManagerWindow(manager).ShowDialog(this);
    }
    else
    {
      var address = item.Tag as string;
      if (address == _selectedRepository)
        return;

      _selectedRepository = address;
    }

    await RunAsync("Loading add-ins…", () => { });
  }

  private void OnSearchChanged(object? sender, TextChangedEventArgs e)
  {
    if (_manager is not null)
      RenderList();
  }

  private void OnSectionChanged(object? sender, SelectionChangedEventArgs e)
  {
    if (!ReferenceEquals(e.Source, Sections) || _manager is null)
      return;

    RenderList(preserveSelection: false);
  }

  private async void OnUninstallAsync(object? sender, RoutedEventArgs e)
  {
    if (_manager is { } manager && AddinsList.SelectedItem is AddinManagerEntry entry)
      await RunAsync("Uninstalling add-in…", () => manager.Uninstall(entry), changesAddins: true);
  }

  private async Task RefreshAsync()
  {
    if (_manager is not { } manager || _busy || !HasEnabledRepositories())
      return;

    var address = Sections.SelectedIndex == 2 ? _selectedRepository : null;
    string? error = null;
    await RunAsync("Checking repositories…", () =>
    {
      error = manager.RefreshRepositories(address);
    });

    if (error is not null)
      ShowError(error);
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

  private void RenderList(bool preserveSelection = true)
  {
    var section = Sections.SelectedIndex;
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
      1 when !HasEnabledRepositories() => "Enable a repository in Gallery to check for updates.",
      2 when !HasEnabledRepositories() => "Enable a repository to browse add-ins.",
      1 => "No updates are available.",
      2 => "No add-ins are listed. Select Refresh to check your repositories.",
      _ => "No add-ins are installed.",
    };
    RenderDetails();
  }

  private void ReportError(Exception exception)
  {
    ShowError(exception.Message);
    Trace.TraceError(exception.ToString());
  }

  private void ShowError(string message)
  {
    Status.Classes.Set("operation-error", true);
    Status.Text = message;
  }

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
    Status.Classes.Set("operation-error", false);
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
          var selectedRepository = _selectedRepository;
          var previousRepositories = _snapshot.Repositories;
          _snapshot = await Task.Run(() => manager.Read(selectedRepository));
          if (Repositories.ItemCount == 0 || !SameRepositories(previousRepositories, _snapshot.Repositories))
            UpdateRepositoryChoices();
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
    Repositories.IsEnabled = !busy;
    RefreshButton.IsEnabled = !busy && HasEnabledRepositories();
    AddinsList.IsEnabled = !busy;
    Actions.IsEnabled = !busy;
    InstallFile.IsEnabled = !busy && _manager is not null;
    CloseButton.IsEnabled = !busy;
    Progress.IsVisible = busy;
  }

  private void UpdateRepositoryChoices()
  {
    var all = new ComboBoxItem { Content = "All Repositories" };
    var choices = new List<ComboBoxItem> { all };
    var selected = all;

    foreach (var repository in _snapshot.Repositories)
    {
      if (!repository.Enabled)
        continue;

      var item = new ComboBoxItem { Content = repository.Title, Tag = repository.Url };
      choices.Add(item);

      if (repository.Url == _selectedRepository)
        selected = item;
    }

    choices.Add(new ComboBoxItem
    {
      IsEnabled = false,
      Content = new Separator { HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Stretch },
      HorizontalContentAlignment = Avalonia.Layout.HorizontalAlignment.Stretch,
    });

    choices.Add(new ComboBoxItem { Content = "Manage Repositories ...", Tag = ManageRepositoriesAction });
    _selectedRepository = selected.Tag as string;
    Repositories.ItemsSource = choices;
    Repositories.SelectedItem = selected;
  }
}
