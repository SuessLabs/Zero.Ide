// Copyright Xeno Innovations, Inc. 2026
// See the LICENSE file in the project root for more information.

using System;
using System.Diagnostics;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Zero.Ide.Addins;

namespace Zero.Ide.Views;

public partial class ExtensionRepositoryManagerWindow : Window
{
  private readonly AddinManagement? _manager;
  private string? _editingUrl;

  public ExtensionRepositoryManagerWindow() => InitializeComponent();

  internal ExtensionRepositoryManagerWindow(AddinManagement manager)
    : this()
  {
    _manager = manager;
    Reload();
  }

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

  private void EndEdit()
  {
    Editor.IsVisible = false;
    RepositoryList.IsEnabled = true;
    RepositoryActions.IsEnabled = true;
    Status.Text = string.Empty;
    RepositoryList.Focus();
  }

  private void OnAdd(object? sender, RoutedEventArgs e) => BeginEdit(null);

  private void OnCancelEdit(object? sender, RoutedEventArgs e) => EndEdit();

  private void OnClose(object? sender, RoutedEventArgs e) => Close();

  private void OnDelete(object? sender, RoutedEventArgs e)
  {
    if (_manager is { } manager && RepositoryList.SelectedItem is AddinRepository repository)
      Apply(() => manager.RemoveRepository(repository.Url));
  }

  private void OnEdit(object? sender, RoutedEventArgs e)
  {
    if (RepositoryList.SelectedItem is AddinRepository repository)
      BeginEdit(repository);
  }

  private void OnSave(object? sender, RoutedEventArgs e)
  {
    if (_manager is { } manager &&
        Apply(() => manager.SaveRepository(_editingUrl, RepositoryTitle.Text ?? "", RepositoryUrl.Text ?? ""), _editingUrl))
      EndEdit();
  }

  private void OnSelectionChanged(object? sender, SelectionChangedEventArgs e)
  {
    EditButton.IsEnabled = RepositoryList.SelectedItem is AddinRepository;
    DeleteButton.IsEnabled = EditButton.IsEnabled;
  }

  private void OnToggleRepository(object? sender, RoutedEventArgs e)
  {
    if (_manager is not { } manager || sender is not CheckBox { DataContext: AddinRepository repository } checkBox)
      return;

    Apply(() => manager.SetRepositoryEnabled(repository.Url, checkBox.IsChecked == true), repository.Url);
  }

  private void Reload(string? selectedUrl = null)
  {
    if (_manager is not { } manager)
      return;

    var repositories = manager.ReadRepositories();
    RepositoryList.ItemsSource = repositories;
    RepositoryList.SelectedItem = Array.Find(repositories, repository => repository.Url == selectedUrl);
  }
}
