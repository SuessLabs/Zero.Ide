// Copyright Xeno Innovations, Inc. 2026
// See the LICENSE file in the project root for more information.

using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.VisualTree;
using Lite.Addins;
using Lite.Addins.Setup;
using Moq;
using Prism.Mvvm;
using Zero.Ide.Addins;
using Zero.Ide.Services.Dialogs;
using Zero.Ide.Services.Events;
using Zero.Ide.ViewModels;
using Zero.Ide.ViewModels.Editor;
using Zero.Ide.Views;
using Zero.Ide.Views.Addins;

namespace Zero.Ide.Tests;

[TestClass]
[DoNotParallelize]
public class AddinManagementTests
{
  [TestMethod]
  public void LegacyStoreMigrationPreservesPreferences()
  {
    var fixture = Directory.CreateTempSubdirectory("zero-store-migration-");
    try
    {
      var registry = Path.Combine(fixture.FullName, "registry");
      var packages = Path.Combine(fixture.FullName, "packages");
      using var host = new AddinHost();
      host.Discover(registry, AppContext.BaseDirectory, packages);
      using (var manager = host.OpenManagement())
      {
        foreach (var feed in manager.ReadRepositories())
          manager.RemoveRepository(feed.Url);

        var legacy = "https://addins.suesslabs.com/Stable/win64/0.5.0/main..mrep";
        manager.SaveRepository(null, "My stable feed", legacy);
        manager.SetRepositoryEnabled(legacy, false);
        manager.SaveRepository(null, "Custom", "https://example.org/custom/");
      }

      using var local = new AddinRegistry(registry, AppContext.BaseDirectory, packages);
      File.WriteAllText(Path.Combine(local.RegistryPath, "default-repositories-v1"), string.Empty);
      using var reopened = host.OpenManagement();
      var feeds = reopened.ReadRepositories();
      Assert.HasCount(2, feeds);
      var stable = feeds.Single(feed => feed.Url == "https://suesslabs.github.io/Zero/Stable/win64/1.0/main.mrep");
      Assert.AreEqual("My stable feed", stable.Title);
      Assert.IsFalse(stable.Enabled);
      Assert.IsTrue(feeds.Any(feed => feed.Url == "https://example.org/custom/main.mrep"));
    }
    finally
    {
      fixture.Delete(true);
    }
  }

  [TestMethod]
  public async Task FailedRefreshShowsRedStatusAndAllowsRetryAsync()
  {
    var fixture = Directory.CreateTempSubdirectory("zero-addin-refresh-test-");
    try
    {
      var registry = Path.Combine(fixture.FullName, "registry");
      var packages = Path.Combine(fixture.FullName, "packages");
      var source = Directory.CreateDirectory(Path.Combine(fixture.FullName, "repository")).FullName;
      var address = new Uri(Path.Combine(source, "main.mrep")).AbsoluteUri;

      using var host = new AddinHost();
      host.Discover(registry, AppContext.BaseDirectory, packages);
      using (var management = host.OpenManagement())
      {
        management.SaveRepository(null, "Test repository", address);
        Assert.IsNotNull(management.RefreshRepositories(address));
      }

      await HeadlessTest.RunAsync(async () =>
      {
        var owner = new Window();
        owner.Show();
        var dialog = new AddinManagerWindow(host);
        var showing = dialog.ShowDialog(owner);
        try
        {
          var dropdown = dialog.FindControl<ComboBox>("Repositories")!;
          var refresh = dialog.FindControl<Button>("RefreshButton")!;
          var status = dialog.FindControl<TextBlock>("Status")!;
          var sections = dialog.FindControl<TabControl>("Sections")!;

          for (var attempt = 0; attempt < 100 && !dropdown.IsEnabled; attempt++)
            await Task.Delay(10);

          sections.SelectedIndex = 2;
          dropdown.SelectedItem = dropdown.Items.OfType<ComboBoxItem>().Single(item => Equals(item.Tag, address));

          for (var attempt = 0; attempt < 100 && !refresh.IsEnabled; attempt++)
            await Task.Delay(10);

          refresh.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));

          for (var attempt = 0; attempt < 100 && !refresh.IsEnabled; attempt++)
            await Task.Delay(10);

          Assert.IsTrue(dialog.IsVisible);
          Assert.IsTrue(refresh.IsEnabled);
          Assert.Contains("Could not get information from repository", status.Text!);
          Assert.AreEqual(Colors.IndianRed, ((ISolidColorBrush)status.Foreground!).Color);

          using var setupRegistry = new AddinRegistry(registry, AppContext.BaseDirectory, packages);
          new SetupService(setupRegistry).BuildRepository(new ConsoleProgressStatus(0), source);

          refresh.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));

          for (var attempt = 0; attempt < 100 && !refresh.IsEnabled; attempt++)
            await Task.Delay(10);

          Assert.IsTrue(refresh.IsEnabled);
          Assert.AreEqual(string.Empty, status.Text);
          Assert.IsFalse(status.Classes.Contains("operation-error"));
        }
        finally
        {
          dialog.Close();
          owner.Close();
        }

        await showing;
      });
    }
    finally
    {
      fixture.Delete(recursive: true);
    }
  }

  [TestMethod]
  public async Task RepositoryPackageCanBeInstalledUpdatedAndRemovedAsync()
  {
    var fixture = Directory.CreateTempSubdirectory("zero-addin-manager-tests-");
    try
    {
      await VerifyPackageLifecycleAsync(fixture.FullName);
    }
    finally
    {
      fixture.Delete(recursive: true);
    }
  }

  [TestMethod]
  public async Task ToolsMenuOpensSearchableAddinManagerAsync()
  {
    var fixture = Directory.CreateTempSubdirectory("zero-addin-manager-ui-");
    try
    {
      using var host = new AddinHost();
      host.Discover(Path.Combine(fixture.FullName, "registry"), AppContext.BaseDirectory,
        Path.Combine(fixture.FullName, "packages"));

      using var events = new IdeEventService();
      await HeadlessTest.RunAsync(async () =>
      {
        ViewModelLocationProvider.SetDefaultViewModelFactory(type => type == typeof(MainWindowViewModel)
          ? new MainWindowViewModel(new EditorViewModel(), Mock.Of<IEditorDialogService>(), events: events)
          : Activator.CreateInstance(type)!);

        var window = new MainWindow { Addins = host };
        window.Show();

        try
        {
          var tools = window.FindControl<MenuItem>("ToolsMenu")!;
          var managerItem = (MenuItem)tools.Items[0]!;
          Assert.AreEqual("_Add-in Manager", managerItem.Header);
          Assert.IsInstanceOfType<Separator>(tools.Items[1]);

          var optionsItem = tools.Items.OfType<MenuItem>().Single(item => item.Header is "_Options...");
          Assert.AreSame(((MainWindowViewModel)window.DataContext!).CmdOptions, optionsItem.Command);

          var gitItem = tools.Items.OfType<MenuItem>().Single(item => item.Header is "Git");
          var buildItem = tools.Items.OfType<MenuItem>().Single(item => item.Header is "Build Monitor");
          Assert.IsTrue(tools.Items.IndexOf(gitItem) < tools.Items.IndexOf(optionsItem));
          Assert.IsTrue(tools.Items.IndexOf(buildItem) < tools.Items.IndexOf(optionsItem));

          managerItem.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
          var manager = (AddinManagerWindow)window.OwnedWindows.Single();
          var sections = manager.FindControl<TabControl>("Sections")!;
          var list = manager.FindControl<ListBox>("AddinsList")!;
          var search = manager.FindControl<TextBox>("Search")!;

          for (var attempt = 0; attempt < 100 && list.ItemCount == 0; attempt++)
            await Task.Delay(10);

          Assert.HasCount(3, sections.Items);
          Assert.Contains(entry => entry.Name == "Git", list.Items.OfType<AddinManagerEntry>());

          var installed = list.Items.OfType<AddinManagerEntry>();
          var zero = installed.Single(entry => Addin.GetIdName(entry.Id) == "Zero.Ide.Addins.ZeroLanguage");
          var nsis = installed.Single(entry => Addin.GetIdName(entry.Id) == "Zero.Ide.Addins.NsisLanguage");
          Assert.AreEqual("Zero Language", zero.Name);
          Assert.AreEqual("NSIS Language", nsis.Name);
          Assert.IsFalse(zero.CanToggle);
          Assert.IsFalse(zero.CanUninstall);
          search.Text = "Git";

          for (var attempt = 0; attempt < 100 && list.ItemCount != 1; attempt++)
            await Task.Delay(10);

          Assert.AreEqual("Git", list.Items.OfType<AddinManagerEntry>().Single().Name);

          sections.SelectedIndex = 2;

          var repositories = manager.FindControl<ComboBox>("Repositories")!;
          Assert.IsTrue(repositories.IsVisible);
          Assert.HasCount(5, repositories.Items);

          var choices = repositories.Items.OfType<ComboBoxItem>().ToArray();
          Assert.AreEqual("All Repositories", choices[0].Content);
          Assert.AreEqual("Zero IDE Extensions Repository", choices[1].Content);
          Assert.AreEqual("Zero IDE Extensions Repository (Beta)", choices[2].Content);
          Assert.IsInstanceOfType<Separator>(choices[3].Content);
          Assert.IsFalse(choices[3].IsEnabled);
          Assert.AreEqual("Manage Repositories ...", choices[4].Content);

          var repositoryItemsSource = repositories.ItemsSource;
          foreach (var choice in choices[1..3])
          {
            repositories.IsDropDownOpen = true;
            repositories.SelectedItem = choice;
            repositories.IsDropDownOpen = false;
            for (var attempt = 0; attempt < 100 && !repositories.IsEnabled; attempt++)
              await Task.Delay(10);

            Assert.AreSame(choice, repositories.SelectedItem);
            Assert.AreSame(repositoryItemsSource, repositories.ItemsSource);
            Assert.AreSame(choices[4], repositories.Items[^1]);
          }

          repositories.SelectedItem = choices[4];
          var repositoryManager = (ExtensionRepositoryManagerWindow)manager.OwnedWindows.Single();
          Assert.AreEqual("Extension Repository Manager", repositoryManager.Title);
          var rows = repositoryManager.FindControl<ListBox>("RepositoryList")!.Items.OfType<AddinRepository>().ToArray();
          Assert.HasCount(3, rows);
          Assert.IsTrue(rows[0].Enabled);
          Assert.AreEqual(choices[1].Tag, rows[0].Url);
          Assert.IsTrue(rows[1].Enabled);
          Assert.AreEqual("Zero IDE Extensions Repository (Alpha)", rows[2].Title);
          Assert.IsFalse(rows[2].Enabled);

          repositoryManager.UpdateLayout();
          var alpha = repositoryManager.GetVisualDescendants().OfType<CheckBox>()
            .Single(checkBox => Equals(checkBox.DataContext, rows[2]));
          alpha.IsChecked = true;
          alpha.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
          repositoryManager.Close();

          for (var attempt = 0; attempt < 100 && !repositories.IsEnabled; attempt++)
            await Task.Delay(10);

          Assert.AreEqual("Zero IDE Extensions Repository (Beta)", ((ComboBoxItem)repositories.SelectedItem!).Content);
          Assert.AreEqual("Zero IDE Extensions Repository (Alpha)", ((ComboBoxItem)repositories.Items[3]!).Content);
          manager.Close();
        }
        finally
        {
          window.Close();
          ViewModelLocationProvider.SetDefaultViewModelFactory(type => Activator.CreateInstance(type)!);
        }
      });
    }
    finally
    {
      fixture.Delete(recursive: true);
    }
  }

  private static async Task VerifyPackageLifecycleAsync(string fixture)
  {
    var registry = Path.Combine(fixture, "registry");
    var packages = Path.Combine(fixture, "packages");
    var repository = Directory.CreateDirectory(Path.Combine(fixture, "repository")).FullName;
    var manifest = Path.Combine(fixture, "Test.addin.xml");

    using var host = new AddinHost();
    host.Discover(registry, AppContext.BaseDirectory, packages);
    using var packageRegistry = new AddinRegistry(registry, AppContext.BaseDirectory, packages);
    var setup = new SetupService(packageRegistry);
    var progress = new ConsoleProgressStatus(0);

    void Publish(string version)
    {
      File.WriteAllText(manifest, $$"""
        <Addin id="Zero.Ide.Test.Package" version="{{version}}" name="Manager Test Package">
          <Dependencies><Addin id="Zero.Ide" version="1.0" /></Dependencies>
        </Addin>
        """);
      Assert.HasCount(1, setup.BuildPackage(progress, repository, manifest));
      setup.BuildRepository(progress, repository);
    }

    Publish("1.0");
    using var manager = host.OpenManagement();
    var repositoryUrl = new Uri(Path.Combine(repository, "main.mrep")).AbsoluteUri;
    var channels = new[] { "Stable", "Beta", "Alpha" };
    CollectionAssert.AreEqual(
      channels.Select(channel => $"https://suesslabs.github.io/Zero/{channel}/win64/1.0/main.mrep").ToArray(),
      manager.ReadRepositories().Select(repository => repository.Url).ToArray());
    manager.SaveRepository(null, "Test Repository", new Uri(repository).AbsoluteUri);
    Assert.IsNull(manager.RefreshRepositories(repositoryUrl));

    Assert.HasCount(4, manager.Read().Repositories);
    Assert.HasCount(1, manager.Read().Gallery);
    Assert.HasCount(1, manager.Read(repositoryUrl).Gallery);

    await manager.InstallAsync(manager.Read().Gallery.Single());
    Assert.IsEmpty(manager.Read().Gallery);

    AddinManagerEntry Installed() => manager.Read().Installed.Single(entry => entry.Name == "Manager Test Package");
    Assert.AreEqual("1.0", Installed().Version);

    manager.SetEnabled(Installed(), false);
    Assert.IsFalse(Installed().Enabled);

    manager.SetEnabled(Installed(), true);
    Assert.IsTrue(Installed().Enabled);

    Publish("2.0");
    Assert.IsNull(manager.RefreshRepositories(repositoryUrl));
    await manager.InstallAsync(manager.Read().Updates.Single());

    Assert.AreEqual("2.0", Installed().Version);
    Assert.IsEmpty(manager.Read().Updates);

    manager.Uninstall(Installed());
    Assert.DoesNotContain(entry => entry.Name == "Manager Test Package", manager.Read().Installed);
    Assert.AreEqual("2.0", manager.Read().Gallery.Single().Version);

    var defaults = manager.ReadRepositories();
    manager.RemoveRepository(defaults[0].Url);
    manager.SetRepositoryEnabled(defaults[2].Url, true);
    manager.SetRepositoryEnabled(repositoryUrl, false);
    Assert.IsEmpty(manager.Read().Gallery);

    var replacementUrl = new Uri(Path.Combine(repository, "renamed.mrep")).AbsoluteUri;
    manager.SaveRepository(repositoryUrl, "Renamed Repository", replacementUrl);
    using var reopened = host.OpenManagement();
    var saved = reopened.ReadRepositories();
    Assert.HasCount(3, saved);
    Assert.DoesNotContain(entry => entry.Url == defaults[0].Url, saved);
    Assert.IsTrue(saved.Single(entry => entry.Url == defaults[2].Url).Enabled);
    Assert.DoesNotContain(entry => entry.Url == repositoryUrl, saved);

    var renamed = saved.Single(entry => entry.Url == replacementUrl);
    Assert.AreEqual("Renamed Repository", renamed.Title);
    Assert.IsFalse(renamed.Enabled);
  }
}
