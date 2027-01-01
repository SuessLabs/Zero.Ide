// Copyright Xeno Innovations, Inc. 2026
// See the LICENSE file in the project root for more information.

using System;
using System.Collections.Generic;

namespace Zero.Ide.Extensibility.Projects;

/// <summary>Optional project binding capability for indexing source text on a background thread.</summary>
public interface ISymbolProvider
{
  /// <summary>Gets the language's identifier comparison rules.</summary>
  StringComparer NameComparer { get; }

  /// <summary>Enumerates definitions and references in ascending UTF-16 offset order.</summary>
  /// <param name="path">Source filename including its language suffix.</param>
  /// <param name="text">Complete editor snapshot, including unsaved edits.</param>
  IEnumerable<SymbolOccurrence> IndexSymbols(string path, string text);

  /// <summary>Checks whether the replacement is a legal identifier for this symbol.</summary>
  /// <param name="symbol">Original declaration and its language-specific namespace.</param>
  /// <param name="name">Proposed identifier without sigils or quoting.</param>
  bool IsValidRename(SymbolOccurrence symbol, string name);
}

/// <summary>Identifies one exact name span within a language-specific symbol namespace.</summary>
/// <param name="Name">Literal identifier text, excluding surrounding syntax.</param>
/// <param name="Offset">Zero-based UTF-16 offset of the first identifier character.</param>
/// <param name="Kind">Language-defined namespace or scope shared by the declaration and its uses.</param>
/// <param name="IsDefinition">True for a declaration and false for a reference.</param>
/// <param name="CanRename">False for externally owned names such as imported functions.</param>
public readonly record struct SymbolOccurrence(string Name, int Offset, string Kind, bool IsDefinition, bool CanRename = true);
