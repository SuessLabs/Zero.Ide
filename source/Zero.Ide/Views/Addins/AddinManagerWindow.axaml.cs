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

namespace Zero.Ide.Views.Addins;

/// <summary>Manages installed add-ins, available packages and repository updates.</summary>
public partial class AddinManagerWindow : Window
{
  private static readonly object ManageRepositoriesAction = new();
  private bool _busy;
  private AddinManagement? _manager;
  private string? _selectedRepository;
  private AddinManagerSnapshot _snapshot = new([], [], [], []);

  /// <summary>Initializes the add-in manager controls.</summary>
  public AddinManagerWindow() => InitializeComponent();

  /// <summary>Connects the manager to the IDE add-in host.</summary>
  /// <param name="host">The host that supplies installed add-ins.</param>
  internal AddinManagerWindow(AddinHost host)
    : this()
  {
    Opened += async (_, _) => await RunAsync("Reading installed add-ins…", () => _manager = host.OpenManagement());
  }

  /// <summary>Disposes the management session when the window closes.</summary>
  /// <param name="e">The event data.</param>
  protected override void OnClosed(EventArgs e)
  {
    _manager?.Dispose();
    base.OnClosed(e);
  }

  /// <summary>Prevents closing during an add-in operation.</summary>
  /// <param name="e">The window closing event data.</param>
  protected override void OnClosing(WindowClosingEventArgs e)
  {
    base.OnClosing(e);
    e.Cancel |= _busy;
  }

  /// <summary>Checks an add-in against the search text.</summary>
  /// <param name="entry">The add-in to test.</param>
  /// <param name="filter">The search text.</param>
  /// <returns>True if the entry matches the filter.</returns>
  private static bool MatchesSearch(AddinManagerEntry entry, string filter)
  {
    foreach (var value in new[] { entry.Name, entry.Category, entry.Description, entry.Id, entry.Author })
    {
      if (value?.Contains(filter, StringComparison.OrdinalIgnoreCase) == true)
        return true;
    }

    return false;
  }

  /// <summary>Compares the previous and current repository lists.</summary>
  /// <param name="previous">The previously displayed repositories.</param>
  /// <param name="current">The latest repositories.</param>
  /// <returns>True if the repository lists match.</returns>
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

  /// <summary>Checks whether any repository is enabled.</summary>
  /// <returns>True if at least one repository is enabled.</returns>
  private bool HasEnabledRepositories()
  {
    foreach (var repository in _snapshot.Repositories)
    {
      if (repository.Enabled)
        return true;
    }

    return false;
  }

  /// <summary>Displays details for the selected add-in.</summary>
  /// <param name="sender">The event source.</param>
  /// <param name="e">The selection changed event data.</param>
  private void OnAddinSelected(object? sender, SelectionChangedEventArgs e) => RenderDetails();

  /// <summary>Closes the add-in manager.</summary>
  /// <param name="sender">The event source.</param>
  /// <param name="e">The routed event data.</param>
  private void OnClose(object? sender, RoutedEventArgs e) => Close();

  /// <summary>Prompts for a local package and installs it.</summary>
  /// <param name="sender">The event source.</param>
  /// <param name="e">The routed event data.</param>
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

  /// <summary>Runs the selected add-in's primary action.</summary>
  /// <param name="sender">The event source.</param>
  /// <param name="e">The routed event data.</param>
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

  /// <summary>Refreshes the repository listing.</summary>
  /// <param name="sender">The event source.</param>
  /// <param name="e">The routed event data.</param>
  private async void OnRefreshAsync(object? sender, RoutedEventArgs e) => await RefreshAsync();

  /// <summary>Handles repository selection and repository management.</summary>
  /// <param name="sender">The event source.</param>
  /// <param name="e">The selection changed event data.</param>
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

  /// <summary>Filters the displayed add-ins as the search text changes.</summary>
  /// <param name="sender">The event source.</param>
  /// <param name="e">The text changed event data.</param>
  private void OnSearchChanged(object? sender, TextChangedEventArgs e)
  {
    if (_manager is not null)
      RenderList();
  }

  /// <summary>Updates the list for the selected section.</summary>
  /// <param name="sender">The event source.</param>
  /// <param name="e">The selection changed event data.</param>
  private void OnSectionChanged(object? sender, SelectionChangedEventArgs e)
  {
    if (!ReferenceEquals(e.Source, Sections) || _manager is null)
      return;

    RenderList(preserveSelection: false);
  }

  /// <summary>Requests removal of the selected add-in.</summary>
  /// <param name="sender">The event source.</param>
  /// <param name="e">The routed event data.</param>
  private async void OnUninstallAsync(object? sender, RoutedEventArgs e)
  {
    if (_manager is { } manager && AddinsList.SelectedItem is AddinManagerEntry entry)
      await RunAsync("Uninstalling add-in…", () => manager.Uninstall(entry), changesAddins: true);
  }

  /// <summary>Checks the selected repositories for changes.</summary>
  /// <returns>A task that completes when the repository refresh finishes.</returns>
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

  /// <summary>Updates details and actions for the current selection.</summary>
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

  /// <summary>Rebuilds the visible list using the current section and filter.</summary>
  /// <param name="preserveSelection">Whether to keep the selected add-in if it remains visible.</param>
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

  /// <summary>Reports a failed management operation.</summary>
  /// <param name="exception">The failure to report.</param>
  private void ReportError(Exception exception)
  {
    ShowError(exception.Message);
    Trace.TraceError(exception.ToString());
  }

  /// <summary>Displays an error in the manager status area.</summary>
  /// <param name="message">The error text to display.</param>
  private void ShowError(string message)
  {
    Status.Classes.Set("operation-error", true);
    Status.Text = message;
  }

  /// <summary>Runs a synchronous management action through the busy and error handlers.</summary>
  /// <param name="status">The progress message shown during the operation.</param>
  /// <param name="operation">The management action to perform.</param>
  /// <param name="changesAddins">Whether success requires reloading add-in contributions.</param>
  /// <returns>A task whose result indicates whether the operation succeeded.</returns>
  private Task<bool> RunAsync(string status, Action operation, bool changesAddins = false) =>
          RunAsync(status, () =>
    {
      operation();
      return Task.CompletedTask;
    }, changesAddins);

  /// <summary>Runs a management operation and refreshes the snapshot on completion.</summary>
  /// <param name="status">The progress message shown during the operation.</param>
  /// <param name="operation">The management action to perform.</param>
  /// <param name="changesAddins">Whether success requires reloading add-in contributions.</param>
  /// <returns>A task whose result indicates whether the operation succeeded.</returns>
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

  /// <summary>Updates control availability while a management operation runs.</summary>
  /// <param name="busy">Whether an operation is in progress.</param>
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

  /// <summary>Rebuilds the repository selector from the current snapshot.</summary>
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
