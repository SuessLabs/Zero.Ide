// Copyright Xeno Innovations, Inc. 2026
// See the LICENSE file in the project root for more information.

using System.Collections.Generic;
using System.Xml;

namespace Zero.Ide.Extensibility.Editor;

/// <summary>Contributes syntax highlighting for one or more file extensions.</summary>
public interface IEditorSyntaxBundle
{
  /// <summary>Gets the supported extensions, including their leading dots.</summary>
  IReadOnlyList<string> FileExtensions { get; }

  /// <summary>Opens an XSHD definition for the requested theme. The caller disposes the reader.</summary>
  /// <param name="darkTheme">True to request colors for a dark editor background.</param>
  /// <returns>A reader over the syntax definition. The caller must dispose it.</returns>
  XmlReader OpenSyntax(bool darkTheme);
}
