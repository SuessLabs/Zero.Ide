// Copyright Xeno Innovations, Inc. 2026
// See the LICENSE file in the project root for more information.

using System.Collections.Generic;
using System.Xml;

namespace Zero.Ide.Extensibility;

/// <summary>Contributes syntax highlighting for one or more file extensions.</summary>
public interface IEditorSyntaxBundle
{
  /// <summary>Gets the supported extensions, including their leading dots.</summary>
  IReadOnlyList<string> FileExtensions { get; }

  /// <summary>Opens an XSHD definition for the requested theme. The caller disposes the reader.</summary>
  XmlReader OpenSyntax(bool darkTheme);
}
