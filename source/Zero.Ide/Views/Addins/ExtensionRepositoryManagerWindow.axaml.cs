// Copyright Xeno Innovations, Inc. 2026
// See the LICENSE file in the project root for more information.

using System;
using System.Diagnostics;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Zero.Ide.Addins;

namespace Zero.Ide.Views.Addins;

/// <summary>Edits the repositories used to discover add-ins.</summary>
public partial class ExtensionRepositoryManagerWindow : Window
{
  private readonly AddinManagement? _manager;
  private string? _editingUrl;

  /// <summary>Initializes the repository manager controls.</summary>
  public ExtensionRepositoryManagerWindow() => InitializeComponent();

  /// <summary>Loads repositories from the active management session.</summary>
  /// <param name="manager">The service that manages repository settings.</param>
  internal ExtensionRepositoryManagerWindow(AddinManagement manager)
    : this()
  {
    _manager = manager;
    Reload();
  }

  /// <summary>Applies a repository change and refreshes the selection.</summary>
  /// <param name="change">The repository update to perform.</param>
  /// <param name="selectedUrl">The address to select after refreshing the list.</param>
  /// <returns>True if the repository change succeeded.</returns>
  private bool Apply(Action change, string? selectedUrl = null)
  {
    try
    {
      change();
      Reload(selectedUrl);
      Status.Text = string.Empty;

      return true;
    }
    catch (Exception exception)
    {
      Status.Text = exception.Message;
      Trace.TraceError(exception.ToString());

      return false;
    }
  }

  /// <summary>Prepares the fields for a new or existing repository.</summary>
  /// <param name="repository">The repository to edit, or null for a new entry.</param>
  private void BeginEdit(AddinRepository? repository)
  {
    _editingUrl = repository?.Url;
    RepositoryTitle.Text = repository?.Title;
    RepositoryUrl.Text = repository?.Url;
    Status.Text = string.Empty;
    Editor.IsVisible = true;
    RepositoryList.IsEnabled = false;
    RepositoryActions.IsEnabled = false;
    RepositoryTitle.Focus();
  }

  /// <summary>Leaves repository editing mode.</summary>
  private void EndEdit()
  {
    Editor.IsVisible = false;
    RepositoryList.IsEnabled = true;
    RepositoryActions.IsEnabled = true;
    Status.Text = string.Empty;
    RepositoryList.Focus();
  }

  /// <summary>Starts adding a repository.</summary>
  /// <param name="sender">The event source.</param>
  /// <param name="e">The routed event data.</param>
  private void OnAdd(object? sender, RoutedEventArgs e) => BeginEdit(null);

  /// <summary>Discards the pending repository edit.</summary>
  /// <param name="sender">The event source.</param>
  /// <param name="e">The routed event data.</param>
  private void OnCancelEdit(object? sender, RoutedEventArgs e) => EndEdit();

  /// <summary>Closes the repository manager.</summary>
  /// <param name="sender">The event source.</param>
  /// <param name="e">The routed event data.</param>
  private void OnClose(object? sender, RoutedEventArgs e) => Close();

  /// <summary>Removes the selected repository.</summary>
  /// <param name="sender">The event source.</param>
  /// <param name="e">The routed event data.</param>
  private void OnDelete(object? sender, RoutedEventArgs e)
  {
    if (_manager is { } manager && RepositoryList.SelectedItem is AddinRepository repository)
      Apply(() => manager.RemoveRepository(repository.Url));
  }

  /// <summary>Loads the selected repository for editing.</summary>
  /// <param name="sender">The event source.</param>
  /// <param name="e">The routed event data.</param>
  private void OnEdit(object? sender, RoutedEventArgs e)
  {
    if (RepositoryList.SelectedItem is AddinRepository repository)
      BeginEdit(repository);
  }

  /// <summary>Commits the repository details entered in the form.</summary>
  /// <param name="sender">The event source.</param>
  /// <param name="e">The routed event data.</param>
  private void OnSave(object? sender, RoutedEventArgs e)
  {
    if (_manager is { } manager &&
        Apply(() => manager.SaveRepository(_editingUrl, RepositoryTitle.Text ?? "", RepositoryUrl.Text ?? ""), _editingUrl))
      EndEdit();
  }

  /// <summary>Updates available actions for the selected repository.</summary>
  /// <param name="sender">The event source.</param>
  /// <param name="e">The selection changed event data.</param>
  private void OnSelectionChanged(object? sender, SelectionChangedEventArgs e)
  {
    EditButton.IsEnabled = RepositoryList.SelectedItem is AddinRepository;
    DeleteButton.IsEnabled = EditButton.IsEnabled;
  }

  /// <summary>Changes whether the repository participates in refreshes.</summary>
  /// <param name="sender">The event source.</param>
  /// <param name="e">The routed event data.</param>
  private void OnToggleRepository(object? sender, RoutedEventArgs e)
  {
    if (_manager is not { } manager || sender is not CheckBox { DataContext: AddinRepository repository } checkBox)
      return;

    Apply(() => manager.SetRepositoryEnabled(repository.Url, checkBox.IsChecked == true), repository.Url);
  }

  /// <summary>Reloads the repository list and restores selection by URL.</summary>
  /// <param name="selectedUrl">The address to select after refreshing the list.</param>
  private void Reload(string? selectedUrl = null)
  {
    if (_manager is not { } manager)
      return;

    var repositories = manager.ReadRepositories();
    RepositoryList.ItemsSource = repositories;
    RepositoryList.SelectedItem = Array.Find(repositories, repository => repository.Url == selectedUrl);
  }
}
