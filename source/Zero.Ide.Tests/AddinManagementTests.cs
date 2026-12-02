// Copyright Xeno Innovations, Inc. 2026
// See the LICENSE file in the project root for more information.

using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Lite.Addins;
using Lite.Addins.Setup;
using Moq;
using Prism.Mvvm;
using Zero.Ide.Addins;
using Zero.Ide.Services;
using Zero.Ide.ViewModels;
using Zero.Ide.Views;

namespace Zero.Ide.Tests;

[TestClass]
[DoNotParallelize]
public class AddinManagementTests
{
  [TestMethod]
  public async Task ToolsMenuOpensSearchableAddinManagerAsync()
  {
    var fixture = Directory.CreateTempSubdirectory("zero-addin-manager-ui-");
    try
    {
      using var host = new AddinHost();
      host.Discover(Path.Combine(fixture.FullName, "registry"), AppContext.BaseDirectory,
        Path.Combine(fixture.FullName, "packages"));

      await HeadlessTest.RunAsync(async () =>
      {
        ViewModelLocationProvider.SetDefaultViewModelFactory(type => type == typeof(MainWindowViewModel)
          ? new MainWindowViewModel(new EditorViewModel(), Mock.Of<IEditorDialogService>())
          : Activator.CreateInstance(type)!);
        var window = new MainWindow { Addins = host };
        window.Show();
        try
        {
          var tools = window.FindControl<MenuItem>("ToolsMenu")!;
          var managerItem = (MenuItem)tools.Items[0]!;
          Assert.AreEqual("_Add-in Manager", managerItem.Header);
          Assert.IsInstanceOfType<Separator>(tools.Items[1]);
          Assert.AreEqual("_Options...", ((MenuItem)tools.Items[2]!).Header);

          managerItem.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
          var manager = (AddinManagerWindow)window.OwnedWindows.Single();
          var sections = manager.FindControl<TabControl>("Sections")!;
          var list = manager.FindControl<ListBox>("AddinsList")!;
          var search = manager.FindControl<TextBox>("Search")!;

          for (var attempt = 0; attempt < 100 && list.ItemCount == 0; attempt++)
            await Task.Delay(10);

          Assert.HasCount(3, sections.Items);
          Assert.IsTrue(list.Items.OfType<AddinManagerEntry>().Any(entry => entry.Name == "Git"));
          search.Text = "Git";

          for (var attempt = 0; attempt < 100 && list.ItemCount != 1; attempt++)
            await Task.Delay(10);

          Assert.AreEqual("Git", list.Items.OfType<AddinManagerEntry>().Single().Name);
          sections.SelectedIndex = 2;
          Assert.IsTrue(manager.FindControl<ComboBox>("Repositories")!.IsVisible);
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
    manager.AddRepository(repositoryUrl);

    Assert.HasCount(1, manager.Read().Repositories);
    Assert.HasCount(1, manager.Read().Gallery);
    Assert.HasCount(1, manager.Read(repositoryUrl).Gallery);

    await manager.InstallAsync(manager.Read().Gallery.Single());
    Assert.HasCount(0, manager.Read().Gallery);

    AddinManagerEntry Installed() => manager.Read().Installed.Single(entry => entry.Name == "Manager Test Package");
    Assert.AreEqual("1.0", Installed().Version);
    manager.SetEnabled(Installed(), false);
    Assert.IsFalse(Installed().Enabled);
    manager.SetEnabled(Installed(), true);
    Assert.IsTrue(Installed().Enabled);

    Publish("2.0");
    manager.RefreshRepositories();
    await manager.InstallAsync(manager.Read().Updates.Single());

    Assert.AreEqual("2.0", Installed().Version);
    Assert.HasCount(0, manager.Read().Updates);

    manager.Uninstall(Installed());
    Assert.IsFalse(manager.Read().Installed.Any(entry => entry.Name == "Manager Test Package"));
    Assert.AreEqual("2.0", manager.Read().Gallery.Single().Version);
  }
}
