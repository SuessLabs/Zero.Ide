// Copyright Xeno Innovations, Inc. 2026
// See the LICENSE file in the project root for more information.

using System.IO;
using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Prism.DryIoc;
using Prism.Ioc;
using Prism.Mvvm;
using Zero.Dbg;
using Zero.Ide.Addins;
using Zero.Ide.Core.Services;
using Zero.Ide.Docking;
using Zero.Ide.Services;
using Zero.Ide.Services.Build;
using Zero.Ide.Services.Debugging;
using Zero.Ide.Services.Dialogs;
using Zero.Ide.Services.Events;
using Zero.Ide.Services.Execution;
using Zero.Ide.Services.Updates;
using Zero.Ide.Services.Workspace;
using Zero.Ide.Themes;
using Zero.Ide.ViewModels;
using Zero.Ide.ViewModels.Dialogs;
using Zero.Ide.ViewModels.Editor;
using Zero.Ide.ViewModels.Options;
using Zero.Ide.Views;
using Zero.Ide.Views.Dialogs;
using Zero.Ide.Views.Editor;
using Zero.Ide.Views.Options;

namespace Zero.Ide;

/// <summary>Initializes the Prism application, registers IDE services and dialogs and creates the main window.</summary>
public partial class App : PrismApplication
{
  public override void Initialize()
  {
    AvaloniaXamlLoader.Load(this);
    DockTabBehavior.Register();
    Resources.MergedDictionaries.Add(IdeThemes.CreateResources());
    base.Initialize();
  }

  /// <summary>Registers add-in and event-service cleanup on desktop exit and completes Prism framework initialization.</summary>
  public override void OnFrameworkInitializationCompleted()
  {
    if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
      desktop.Exit += (_, _) =>
      {
        Container.Resolve<AddinHost>().Dispose();
        Container.Resolve<IIdeEventService>().Dispose();
      };

    base.OnFrameworkInitializationCompleted();
  }

  protected override AvaloniaObject CreateShell()
  {
    var addins = Container.Resolve<AddinHost>();
    DataTemplates.Add(new DockViewLocator(addins));

    var window = Container.Resolve<MainWindow>();
    window.Addins = addins;

    if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime { Args: [var path, ..] })
      window.StartupFilePath = path;

    return window;
  }

  protected override void RegisterTypes(IContainerRegistry containerRegistry)
  {
    // Services
    containerRegistry.RegisterSingleton<UserProfileService>();
    containerRegistry.RegisterInstance(AddinHost.Default);
    containerRegistry.RegisterSingleton<IIdeEventService, IdeEventService>();
    containerRegistry.RegisterSingleton<IEditorDialogService, EditorDialogService>();
    containerRegistry.RegisterSingleton<ICompilerService, CompilerService>();
    containerRegistry.RegisterSingleton<IProgramRunner, ProgramRunner>();
    containerRegistry.RegisterSingleton<EditorExecutionCoordinator>();
    containerRegistry.RegisterSingleton<IDebugSession, IdeDebugSession>();
    containerRegistry.RegisterSingleton<IUpdateService, UpdateService>();

    // TODO: Consider using the container to resolve ISettingsService instead of creating a new instance.
    ////containerRegistry.RegisterSingleton<ISettingsService, IniSettingsService>();
    ////var settings = Container.Resolve<ISettingsService>();
    var settings = new IniSettingsService();
    containerRegistry.RegisterInstance<ISettingsService>(settings);
    containerRegistry.RegisterInstance(new WorkspaceStateStore(
      Path.Combine(Path.GetDirectoryName(settings.FilePath)!, WorkspaceStateStore.WorkspacesFolder)));
    containerRegistry.RegisterInstance(new RecentWorkspaceService(
      Path.Combine(Path.GetDirectoryName(settings.FilePath)!, RecentWorkspaceService.RecentWorkspacesFile)));

    RequestedThemeVariant = IdeThemes.GetVariant(settings.Ide.Theme);
    settings.SettingsChanged += (_, _) => RequestedThemeVariant = IdeThemes.GetVariant(settings.Ide.Theme);

    // ViewModels
    containerRegistry.Register<EditorViewModel>();
    containerRegistry.RegisterSingleton<MainWindowViewModel>();

    // Dialogs
    containerRegistry.RegisterDialog<NewFileDialogView, NewFileDialogViewModel>();
    containerRegistry.RegisterDialogWindow<NewFileDialogWindow>(nameof(NewFileDialogWindow));
    containerRegistry.RegisterDialog<NewProjectDialogView, NewProjectDialogViewModel>();
    containerRegistry.RegisterDialogWindow<NewProjectDialogWindow>(nameof(NewProjectDialogWindow));
    containerRegistry.RegisterDialog<EditorDialogView, EditorDialogViewModel>();
    containerRegistry.RegisterDialogWindow<EditorDialogWindow>(nameof(EditorDialogWindow));
    containerRegistry.RegisterDialog<AboutDialogView, AboutDialogViewModel>();
    containerRegistry.RegisterDialogWindow<AboutDialogWindow>(nameof(AboutDialogWindow));
    containerRegistry.RegisterDialog<OptionsDialogView, OptionsDialogViewModel>();
    containerRegistry.RegisterDialogWindow<OptionsDialogWindow>(nameof(OptionsDialogWindow));

    // Windows
    ViewModelLocationProvider.Register<MainWindow, MainWindowViewModel>();
  }
}
