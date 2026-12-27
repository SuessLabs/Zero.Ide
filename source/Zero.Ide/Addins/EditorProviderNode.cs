// Copyright Xeno Innovations, Inc. 2026
// See the LICENSE file in the project root for more information.

using Lite.Addins;

namespace Zero.Ide.Addins;

/// <summary>Registers an editor provider for optional MIME types.</summary>
public sealed class EditorProviderNode : TypeExtensionNode
{
  /// <summary>Gets the comma-separated MIME IDs handled by this provider.</summary>
  [NodeAttribute("mimeTypes")]
  public string MimeTypes { get; private set; } = string.Empty;
}
