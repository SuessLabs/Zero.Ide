// Copyright Xeno Innovations, Inc. 2026
// See the LICENSE file in the project root for more information.

using System;
using System.Collections.Generic;
using System.IO;
using Avalonia.Controls;
using Lite.Addins;
using Zero.Ide.Core.Services;
using Zero.Ide.Extensibility;
using Zero.Ide.Extensibility.Build;
using Zero.Ide.Extensibility.Commands;
using Zero.Ide.Extensibility.Dialogs;
using Zero.Ide.Extensibility.Editor;
using Zero.Ide.Extensibility.Formatting;
using Zero.Ide.Extensibility.Options;
using Zero.Ide.Extensibility.Projects;
using Zero.Ide.Extensibility.Welcome;
using Zero.Ide.Services.Projects;
using Zero.Ide.Services.Workspace;
using Zero.Ide.Templates;

namespace Zero.Ide.Addins;

/// <summary>Discovers IDE extensions and owns the lifetime of activated add-in instances.</summary>
public sealed class AddinHost : IDisposable
{
  private const string AddinRegistryFolder = "Cache";

  private const string AddinsPackagesFolder = "Packages";

  private const string OptionsAnchorId = IdeCommandId.ToolsOptions;

  private readonly Dictionary<ToolsCommandNode, IIdeCommand> _active = [];
  private readonly Dictionary<string, ICompilerProvider> _compilers = [];
  private readonly AddinEngine _engine = new();
  private readonly Lazy<ProjectWorkspaceLoader> _workspaces;

  private bool _disposed;
  private EditorProviders<IEditorIntelliSenseProvider>? _editorIntelliSenseProviders;
  private EditorProviders<IEditorSyntaxBundle>? _editorSyntaxBundles;
  private Dictionary<string, FileTemplate[]>? _fileTemplates;
  private MimeTypeRegistry? _mimeTypes;
  private bool _registryScanned;

  private string? _startupPath;

  /// <summary>Initializes a registry whose project mappings are built once on first use.</summary>
  public AddinHost()
  {
    _workspaces = new Lazy<ProjectWorkspaceLoader>(() =>
    {
      EnsureDefaultRegistry();
      return new ProjectWorkspaceLoader(new ProjectBindings(GetExtensionNodesFromPath<IProjectBinding>(AddinPath.IdeProjectBindings)), this);
    });
  }

  /// <summary>Default registry shared by the desktop shell and standalone editor components.</summary>
  internal static AddinHost Default { get; } = new();

  /// <summary>Gets the cached project and compiler mappings for this registry.</summary>
  internal ProjectWorkspaceLoader Workspaces => _workspaces.Value;

  public IReadOnlyList<IProjectPropertiesPageProvider> GetProjectPropertiesPages()
  {
    EnsureDefaultRegistry();
    return GetExtensionNodesFromPath<IProjectPropertiesPageProvider>(AddinPath.IdeProjectProperties);
  }

  public ICodeFormatter? GetCodeFormatter(string extension)
  {
    EnsureDefaultRegistry();
    foreach (var formatter in GetExtensionNodesFromPath<ICodeFormatter>(AddinPath.IdeCodeFormatters))
      if (formatter.Supports(extension))
        return formatter;

    return null;
  }

  internal MimeTypeRegistry GetMimeTypes()
  {
    EnsureDefaultRegistry();
    return _mimeTypes ??= new MimeTypeRegistry(_engine.GetExtensionNodes<MimeTypeNode>(AddinPath.IdeMimeTypes));
  }

  /// <summary>Creates welcome content from the first available provider in extension order.</summary>
  public IdeWelcomePage? CreateWelcomePage()
  {
    EnsureDefaultRegistry();

    foreach (TypeExtensionNode node in _engine.GetExtensionNodes(AddinPath.IdeWelcomePageProviders, typeof(TypeExtensionNode)))
    {
      try
      {
        if (node.CreateInstance() is IWelcomePageProvider provider && provider.CreatePage() is { } page)
          return page;
      }
      catch (Exception ex)
      {
        System.Diagnostics.Trace.TraceError($"Could not create welcome content from '{node.Id}': {ex}");
      }
    }

    return null;
  }

  /// <summary>Discovers Tools commands from the installation and the current user's add-in directory.</summary>
  /// <returns>The menu contributions available for activation.</returns>
  public IReadOnlyList<AddinCommand> Discover()
  {
    EnsureDefaultRegistry();
    return ReadCommands();
  }

  /// <summary>Scans installed manifests and returns menu metadata without activating commands.</summary>
  /// <param name="registryPath">The writable IDE-specific registry directory.</param>
  /// <param name="startupPath">The directory containing the host manifest and binaries.</param>
  /// <param name="addinsPath">The directory containing installed add-in packages.</param>
  /// <returns>A snapshot of commands contributed by installed add-ins.</returns>
  public IReadOnlyList<AddinCommand> Discover(string registryPath, string startupPath, string addinsPath)
  {
    InitializeRegistry(registryPath, startupPath, addinsPath);
    return ReadCommands();
  }

  /// <summary>Releases activated commands and shuts down the add-in registry.</summary>
  public void Dispose()
  {
    if (_disposed)
      return;

    _disposed = true;
    foreach (var command in _active.Values)
    {
      try { command.Dispose(); }
      catch (Exception ex) { System.Diagnostics.Trace.TraceError(ex.ToString()); }
    }

    _active.Clear();
    _editorIntelliSenseProviders = null;
    _editorSyntaxBundles = null;

    if (!_engine.IsInitialized)
      return;

    // Lite.Addins can invalidate its registry before clearing cached extension nodes.
    try
    {
      _engine.Shutdown();
    }
    catch (InvalidOperationException ex)
    {
      System.Diagnostics.Trace.TraceError(ex.ToString());
    }
  }

  public ICompilerProvider GetCompiler(string id)
  {
    EnsureDefaultRegistry();

    if (_compilers.TryGetValue(id, out var compiler))
      return compiler;

    foreach (TypeExtensionNode node in _engine.GetExtensionNodes(AddinPath.IdeCompilerProviders, typeof(TypeExtensionNode)))
    {
      if (node.Id == id)
        return _compilers[id] = (ICompilerProvider)node.CreateInstance();
    }

    throw new InvalidOperationException($"Enable the compiler add-in for {id} before building.");
  }

  /// <summary>Activates the compiler selected by the default project binding.</summary>
  public ICompilerProvider GetDefaultCompiler() => GetCompiler(Workspaces.Bindings.DefaultBinding.CompilerId);

  /// <summary>Loads the first available editor change baseline provider.</summary>
  /// <returns>The provider that can create a baseline for the current editor content.</returns>
  public IEditorChangeBaselineProvider? GetEditorChangeBaselineProvider()
  {
    EnsureDefaultRegistry();
    var providers = GetExtensionNodesFromPath<IEditorChangeBaselineProvider>(AddinPath.IdeEditorChangesBaseline);
    return providers.Count > 0 ? providers[0] : null;
  }

  /// <summary>Finds the IntelliSense provider registered for a file extension, including its leading dot.</summary>
  public IEditorIntelliSenseProvider? GetEditorIntelliSenseProvider(string extension) =>
    GetEditorIntelliSenseProviders().ByExtension.GetValueOrDefault(extension);

  /// <summary>Finds the IntelliSense provider for a filename using its MIME type and extension.</summary>
  public IEditorIntelliSenseProvider? GetEditorIntelliSenseProviderForFile(string fileName) =>
    FindEditorProviderForFile(GetEditorIntelliSenseProviders(), fileName);

  /// <summary>Finds the syntax bundle registered for a file extension, including its leading dot.</summary>
  public IEditorSyntaxBundle? GetEditorSyntaxBundle(string extension) =>
    GetEditorSyntaxBundles().ByExtension.GetValueOrDefault(extension);

  /// <summary>Finds the syntax bundle for a filename using its MIME type and extension.</summary>
  public IEditorSyntaxBundle? GetEditorSyntaxBundleForFile(string fileName) =>
    FindEditorProviderForFile(GetEditorSyntaxBundles(), fileName);

  /// <summary>Lists named file outputs available for standalone or project creation.</summary>
  public IReadOnlyList<FileTemplate> GetFileTemplates()
  {
    List<FileTemplate> templates = [];
    foreach (var group in ReadFileTemplates().Values)
      foreach (var file in group)
        if (!string.IsNullOrWhiteSpace(file.Name))
          templates.Add(file);

    templates.Sort((a, b) => StringComparer.CurrentCultureIgnoreCase.Compare(a.Title, b.Title));
    return templates;
  }

  /// <summary>Loads Options pages contributed by installed add-ins.</summary>
  public IReadOnlyList<IOptionsPageProvider> GetOptionsPages()
  {
    EnsureDefaultRegistry();
    return GetExtensionNodesFromPath<IOptionsPageProvider>(AddinPath.IdeOptionsPages);
  }

  /// <summary>Resolves registered templates on demand, isolating malformed add-ins from other choices.</summary>
  /// <returns>A snapshot of project templates contributed by installed add-ins.</returns>
  public IReadOnlyList<ProjectTemplate> GetProjectTemplates()
  {
    EnsureDefaultRegistry();

    var files = ReadFileTemplates();
    var projects = new List<ProjectTemplate>();
    ReadTemplates(AddinPath.IdeProjectTemplates, node => projects.Add(ProjectTemplate.Read(node, files, Workspaces)));
    return projects;
  }

  /// <summary>Loads the first available provider for the Welcome Page news column.</summary>
  public IWelcomeNewsProvider? GetWelcomeNewsProvider()
  {
    EnsureDefaultRegistry();
    var providers = GetExtensionNodesFromPath<IWelcomeNewsProvider>(AddinPath.IdeWelcomeNewsProviders);
    return providers.Count > 0 ? providers[0] : null;
  }

  /// <summary>Opens a setup registry without changing the extension instances running in this session.</summary>
  public AddinManagement OpenManagement()
  {
    EnsureDefaultRegistry();
    var registry = _engine.Registry;

    return new AddinManagement(
      new AddinRegistry(
        registry.RegistryPath,
        _startupPath!,
        registry.DefaultAddinsFolder,
        registry.RegistryPath));
  }

  /// <summary>Initializes the control before positioning its menu. The add-in owns activation.</summary>
  internal static void ConfigureStatusBarItem(Control item, string path, IIdeExtensionContext? context)
  {
    if (item is IIdeContextAware aware)
      aware.Initialize(context ?? throw new InvalidOperationException("Status bar item requires IDE services."));

    if (item.ContextMenu is { } menu)
    {
      menu.PlacementTarget = item;
      menu.Placement = path == AddinPath.IdeStatusBarLeft
        ? PlacementMode.TopEdgeAlignedLeft
        : PlacementMode.TopEdgeAlignedRight;
    }
  }

  /// <summary>Creates status bar controls for one window on the UI thread.</summary>
  /// <param name="path">The path to the status bar items.</param>
  /// <param name="settings">The window's settings service for controls that consume add-in options.</param>
  /// <param name="context">Window services for controls implementing IIdeContextAware.</param>
  /// <returns>A list of status bar controls.</returns>
  internal IReadOnlyList<Control> CreateStatusBarItems(
    string path, ISettingsService? settings = null, IIdeExtensionContext? context = null)
  {
    EnsureDefaultRegistry();
    var items = GetExtensionNodesFromPath<Control>(path, item => ConfigureStatusBarItem(item, path, context));

    if (settings is null)
      return items;

    foreach (var item in items)
    {
      if (item is not IAddinOptionsConsumer consumer)
        continue;

      item.AttachedToVisualTree += (_, _) =>
      {
        settings.SettingsChanged += Reload;
        Reload(settings, EventArgs.Empty);
      };

      item.DetachedFromVisualTree += (_, _) => settings.SettingsChanged -= Reload;

      void Reload(object? sender, EventArgs args)
      {
        try
        {
          consumer.ApplyOptions(settings.ReadAddinOptions(consumer.OptionsKey));
        }
        catch (Exception ex)
        {
          System.Diagnostics.Trace.TraceError($"Could not update options for {item.GetType().Name}: {ex}");
        }
      }
    }

    return items;
  }

  /// <summary>Initializes the application registry before reading any extension point.</summary>
  private void EnsureDefaultRegistry()
  {
    var directory = Path.Combine(
      Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
      "ZeroIDE",
      "Addins");

    // The Lite.Addins cache contains engine type names and cannot reuse Mono.Addins scan data.
    InitializeRegistry(
      Path.Combine(directory, AddinRegistryFolder),
      AppContext.BaseDirectory,
      Path.Combine(directory, AddinsPackagesFolder));
  }

  /// <summary>Activates and invokes the selected command, reusing its instance on subsequent invocations.</summary>
  /// <param name="node">The discovery node representing the command.</param>
  /// <param name="context">The IDE services supplied to the command.</param>
  private void Execute(ToolsCommandNode node, IIdeExtensionContext context)
  {
    ObjectDisposedException.ThrowIf(_disposed, this);
    if (!_active.TryGetValue(node, out var command))
    {
      command = (IIdeCommand)node.CreateInstance();
      _active.Add(node, command);
    }

    command.Execute(context);
  }

  /// <summary>Creates a list of add-in extension instances from the specified extension path that are assignable to the requested type.</summary>
  /// <remarks>Extension nodes that fail during instantiation are skipped, and each failure is written to the trace error output.</remarks>
  /// <typeparam name="T">The contribution type to load from extension nodes.</typeparam>
  /// <param name="path">The extension path used to discover contribution nodes.</param>
  /// <param name="initialize">Optional initialization isolated by the same error handling as construction.</param>
  /// <returns>A list containing successfully created instances of type <c>T</c>.</returns>
  private List<T> GetExtensionNodesFromPath<T>(string path, Action<T>? initialize = null)
  {
    var providers = new List<T>();
    foreach (TypeExtensionNode node in _engine.GetExtensionNodes(path, typeof(TypeExtensionNode)))
    {
      try
      {
        if (node.CreateInstance() is T provider)
        {
          initialize?.Invoke(provider);
          providers.Add(provider);
        }
      }
      catch (Exception ex)
      {
        System.Diagnostics.Trace.TraceError($"Could not load add-in extension '{node.Id}': {ex}");
      }
    }

    return providers;
  }

  /// <summary>Scans the initialized registry once per application session.</summary>
  /// <param name="registryPath">The writable registry directory.</param>
  /// <param name="startupPath">The directory with the IDE root manifest.</param>
  /// <param name="addinsPath">The user package directory scanned for add-ins.</param>
  private void InitializeRegistry(string registryPath, string startupPath, string addinsPath)
  {
    ObjectDisposedException.ThrowIf(_disposed, this);
    if (_registryScanned)
      return;

    if (!_engine.IsInitialized)
    {
      Directory.CreateDirectory(registryPath);
      _engine.Initialize(registryPath, addinsPath, registryPath, startupPath);
    }

    _engine.Registry.Update();
    _startupPath = startupPath;
    _registryScanned = true;
  }

  /// <summary>Reads Tools menu metadata from the registry.</summary>
  /// <returns>The Tools commands available to the shell.</returns>
  private IReadOnlyList<AddinCommand> ReadCommands()
  {
    var commands = new List<AddinCommand>();
    var nodes = _engine.GetExtensionNodes(AddinPath.IdeCommands);
    var optionsAnchor = nodes[OptionsAnchorId];
    var beforeOptions = optionsAnchor is not null;

    foreach (var node in nodes)
    {
      if (ReferenceEquals(node, optionsAnchor))
        beforeOptions = false;
      else if (node is ToolsCommandNode command)
        commands.Add(new AddinCommand(command.Id, command.Label, context => Execute(command, context)) { BeforeOptions = beforeOptions });
    }

    return commands;
  }

  private T? FindEditorProviderForFile<T>(EditorProviders<T> providers, string fileName) where T : class
  {
    if (providers.ByMimeType.Count > 0)
    {
      var mimeTypes = GetMimeTypes();
      if (mimeTypes.FindForFile(fileName) is { } mimeType)
      {
        foreach (var id in mimeTypes.GetInheritanceChain(mimeType.Id))
          if (providers.ByMimeType.TryGetValue(id, out var provider))
            return provider;
      }
    }

    var extension = Path.GetExtension(fileName);
    return extension.Length > 0 ? providers.ByExtension.GetValueOrDefault(extension) : null;
  }

  private EditorProviders<IEditorIntelliSenseProvider> GetEditorIntelliSenseProviders()
  {
    EnsureDefaultRegistry();
    return _editorIntelliSenseProviders ??= ReadEditorExtensions<IEditorIntelliSenseProvider>(
      AddinPath.IdeTextEditorExtensions, static provider => provider.FileExtensions);
  }

  private EditorProviders<IEditorSyntaxBundle> GetEditorSyntaxBundles()
  {
    EnsureDefaultRegistry();
    return _editorSyntaxBundles ??= ReadEditorExtensions<IEditorSyntaxBundle>(
      AddinPath.IdeEditorBundles, static bundle => bundle.FileExtensions);
  }

  private EditorProviders<T> ReadEditorExtensions<T>(string path, Func<T, IReadOnlyList<string>> getFileExtensions)
    where T : class
  {
    var providers = new EditorProviders<T>();
    foreach (TypeExtensionNode node in _engine.GetExtensionNodes(path, typeof(TypeExtensionNode)))
    {
      try
      {
        if (node.CreateInstance() is not T provider)
          continue;

        foreach (var fileExtension in getFileExtensions(provider))
          providers.ByExtension.TryAdd(fileExtension, provider);

        if (node is EditorProviderNode editorNode)
          foreach (var mimeType in editorNode.MimeTypes.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
            providers.ByMimeType.TryAdd(mimeType, provider);
      }
      catch (Exception ex)
      {
        System.Diagnostics.Trace.TraceError($"Could not load editor extension '{node.Id}': {ex}");
      }
    }

    return providers;
  }

  private sealed class EditorProviders<T> where T : class
  {
    internal Dictionary<string, T> ByExtension { get; } = new(StringComparer.OrdinalIgnoreCase);

    internal Dictionary<string, T> ByMimeType { get; } = new(StringComparer.OrdinalIgnoreCase);
  }

  /// <summary>Shares the file definitions used by both dialogs for the lifetime of the registry.</summary>
  private Dictionary<string, FileTemplate[]> ReadFileTemplates()
  {
    EnsureDefaultRegistry();
    if (_fileTemplates is null)
    {
      var files = new Dictionary<string, FileTemplate[]>(StringComparer.Ordinal);
      ReadTemplates(AddinPath.IdeFileTemplates, node => files.Add(node.Id, FileTemplate.Read(node)));
      _fileTemplates = files;
    }

    return _fileTemplates;
  }

  /// <summary>Isolates malformed contributions so other templates stay available.</summary>
  /// <param name="path">Extension point to enumerate.</param>
  /// <param name="load">Reader for one add-in declaration.</param>
  private void ReadTemplates(string path, Action<TemplateNode> load)
  {
    foreach (TemplateNode node in _engine.GetExtensionNodes(path, typeof(TemplateNode)))
    {
      try
      {
        load(node);
      }
      catch (Exception ex)
      {
        System.Diagnostics.Trace.TraceError($"Cannot load template '{node.Id}' from {path}: {ex}");
      }
    }
  }

  public class Folder
  {
    public const string Blarg = "Cache";
  }
}

/// <summary>Contains the metadata and activation callback for a discovered Tools menu command.</summary>
/// <param name="Id">The command ID from the add-in manifest.</param>
/// <param name="Label">The text displayed in the Tools menu.</param>
/// <param name="Execute">The callback that activates or reuses the command and invokes it.</param>
public sealed record AddinCommand(string Id, string Label, Action<IIdeExtensionContext> Execute)
{
  /// <summary>Gets whether Lite.Addins placed this command before the Tools Options anchor.</summary>
  public bool BeforeOptions { get; init; }
}
