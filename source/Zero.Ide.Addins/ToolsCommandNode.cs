// Copyright Xeno Innovations, Inc. 2026
// See the LICENSE file in the project root for more information.

using Mono.Addins;

namespace Zero.Ide.Addins;

/// <summary>Describes a Tools menu command without instantiating its add-in.</summary>
public sealed class ToolsCommandNode : TypeExtensionNode
{
  /// <summary>Gets the menu text declared by the add-in manifest.</summary>
  [NodeAttribute("label", true)]
  public string Label { get; private set; } = string.Empty;
}
