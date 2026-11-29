// Copyright Xeno Innovations, Inc. 2026
// See the LICENSE file in the project root for more information.

using System;
using System.Collections.Generic;
using System.IO;
using Mono.Addins;
using Zero.Ide.Extensibility;

namespace Zero.Ide.Addins;

/// <summary>Discovers Tools commands and owns the lifetime of activated add-in instances.</summary>
public sealed class AddinHost : IDisposable
{
  private const string CommandsPath = "/Zero/Ide/Commands";
  private readonly AddinEngine _engine = new();
  private readonly Dictionary<ToolsCommandNode, IIdeCommand> _active = [];
  private bool _disposed;

  /// <summary>Scans installed manifests and returns menu metadata without activating commands.</summary>
  /// <param name="registryPath">The writable IDE-specific registry directory.</param>
  /// <param name="startupPath">The directory containing the host manifest and binaries.</param>
  /// <param name="addinsPath">The directory containing installed add-in packages.</param>
  /// <returns>A snapshot of commands contributed by installed add-ins.</returns>
  public IReadOnlyList<AddinCommand> Discover(string registryPath, string startupPath, string addinsPath)
  {
    ObjectDisposedException.ThrowIf(_disposed, this);
    Directory.CreateDirectory(registryPath);
    _engine.Initialize(registryPath, addinsPath, registryPath, startupPath);
    _engine.Registry.Update();

    var commands = new List<AddinCommand>();
    foreach (ToolsCommandNode node in _engine.GetExtensionNodes(CommandsPath, typeof(ToolsCommandNode)))
      commands.Add(new AddinCommand(node.Label, context => Execute(node, context)));

    return commands;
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
    if (!_engine.IsInitialized)
      return;

    // Mono.Addins can invalidate its registry before clearing cached extension nodes.
    try
    {
      _engine.Shutdown();
    }
    catch (InvalidOperationException ex)
    {
      System.Diagnostics.Trace.TraceError(ex.ToString());
    }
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
}

/// <summary>Contains the metadata and activation callback for a discovered Tools menu command.</summary>
/// <param name="Label">The text displayed in the Tools menu.</param>
/// <param name="Execute">The callback that activates or reuses the command and invokes it.</param>
public sealed record AddinCommand(string Label, Action<IIdeExtensionContext> Execute);
