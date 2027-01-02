// Copyright 2026-2027 Xeno Innovations, Inc.
// See the LICENSE file in the project root for more information.
// File: ProjectBindings.cs

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using Zero.Ide.Extensibility.Editor;
using Zero.Ide.Extensibility.Projects;
using Zero.Ide.Services.Workspace;

namespace Zero.Ide.Services.Projects;

/// <summary>Indexes project and source suffixes once per add-in registry, independently of file templates.</summary>
internal sealed class ProjectBindings
{
  private readonly Dictionary<string, IProjectBinding> _compilers = new(StringComparer.OrdinalIgnoreCase);
  private readonly IProjectBinding? _default;
  private readonly Dictionary<string, ProjectFileType> _files = new(StringComparer.OrdinalIgnoreCase);
  private readonly Dictionary<string, IEditorProductivityProvider> _productivity = new(StringComparer.OrdinalIgnoreCase);
  private readonly Dictionary<string, IProjectBinding> _projects = new(StringComparer.OrdinalIgnoreCase);
  private readonly Dictionary<string, ISymbolProvider> _symbols = new(StringComparer.OrdinalIgnoreCase);

  /// <summary>Registers valid bindings in extension order without allowing later contributions to hijack a suffix.</summary>
  /// <param name="bindings">Enabled project bindings supplied by Lite.Addins.</param>
  internal ProjectBindings(IEnumerable<IProjectBinding> bindings)
  {
    foreach (var binding in bindings)
    {
      try
      {
        var extension = binding.ProjectExtension;
        var types = new List<ProjectFileType>(binding.FileTypes);
        var claimed = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        Validate(extension);

        if (_files.ContainsKey(extension))
          throw new InvalidDataException($"A source type already uses {extension}.");

        foreach (var file in types)
        {
          Validate(file.Extension);
          if (file.Buildable && _compilers.ContainsKey(file.Extension))
            throw new InvalidDataException($"Compiler already registered for {file.Extension}.");
        }

        if (string.IsNullOrWhiteSpace(binding.CompilerId) || string.IsNullOrWhiteSpace(binding.EntryElement))
          throw new InvalidDataException("A compiler ID and entry element are required.");

        var isDefault = binding.IsDefault;
        _projects.Add(extension, binding);

        if (isDefault)
          _default ??= binding;

        foreach (var file in types)
        {
          if (_files.TryAdd(file.Extension, file))
          {
            if (binding is ISymbolProvider provider)
              _symbols.Add(file.Extension, provider);
            if (binding is IEditorProductivityProvider productivity)
              _productivity.Add(file.Extension, productivity);
          }

          if (file.Buildable)
            _compilers.Add(file.Extension, binding);
        }

        // Reject malformed or conflicting suffixes before publishing the binding.
        void Validate(string suffix)
        {
          if (suffix.Length < 2 || suffix[0] != '.' || suffix.IndexOfAny(['/', '\\', '*', '?', ':', ' ']) >= 0 ||
              suffix.IndexOf('.', 1) >= 0 || suffix.Equals(ProjectWorkspaceLoader.SolutionExtension, StringComparison.OrdinalIgnoreCase) ||
              !claimed.Add(suffix) || _projects.ContainsKey(suffix))
            throw new InvalidDataException($"Invalid or conflicting extension '{suffix}'.");
        }
      }
      catch (Exception ex)
      {
        Trace.TraceError($"Cannot register project binding {binding.GetType().FullName}: {ex}");
      }
    }
  }

  /// <summary>Gets the default project binding or throws if none is enabled.</summary>
  internal IProjectBinding DefaultBinding => _default ?? throw new InvalidOperationException("Enable a default project binding before building.");

  /// <summary>Gets registered project suffixes including the leading dot.</summary>
  internal IEnumerable<string> ProjectExtensions => _projects.Keys;

  /// <summary>Gets all registered source and auxiliary file suffixes.</summary>
  internal IEnumerable<string> SourceExtensions => _files.Keys;

  /// <summary>Finds a compiler by the actual saved path or the proposed editor filename.</summary>
  /// <param name="path">Source path, or null before a document has been selected.</param>
  /// <returns>The binding for a buildable input, or null if no compiler handles it.</returns>
  internal IProjectBinding? Compiler(string? path) => _compilers.GetValueOrDefault(Path.GetExtension(path) ?? "");

  /// <summary>Finds metadata for an editor file, including non-buildable headers.</summary>
  /// <param name="extension">Source suffix with its leading dot.</param>
  /// <returns>The registered file type, or null for an unknown suffix.</returns>
  internal ProjectFileType? FileType(string extension) => _files.GetValueOrDefault(extension);

  /// <summary>Finds the folding and snippet provider for a registered source or header.</summary>
  /// <param name="path">File name supplied by the active editor.</param>
  internal IEditorProductivityProvider? Productivity(string path) => _productivity.GetValueOrDefault(Path.GetExtension(path));

  /// <summary>Finds the binding that reads a project manifest.</summary>
  /// <param name="extension">Project suffix with its leading dot.</param>
  /// <returns>The registered project binding, or null for an unknown suffix.</returns>
  internal IProjectBinding? Project(string extension) => _projects.GetValueOrDefault(extension);

  /// <summary>Rejects unsupported input before invoking any compiler or cleanup operation.</summary>
  /// <param name="path">Local source file selected for the operation.</param>
  /// <returns>The binding for the requested build input.</returns>
  /// <exception cref="InvalidOperationException">No compiler handles the selected file.</exception>
  internal IProjectBinding RequireCompiler(string path) => Compiler(path) ??
    throw new InvalidOperationException($"No compiler is registered for '{Path.GetExtension(path)}'. Enable a compatible compiler add-in.");

  /// <summary>Resolves the symbol provider registered for a source or header file.</summary>
  /// <param name="path">Source path supplied by the editor or workspace.</param>
  internal ISymbolProvider? Symbols(string path) => _symbols.GetValueOrDefault(Path.GetExtension(path));
}
