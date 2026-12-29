// Copyright Xeno Innovations, Inc. 2026
// See the LICENSE file in the project root for more information.

namespace Zero.Ide.Extensibility.Workbench;

/// <summary>Represents a docked text panel owned by the IDE.</summary>
public interface IIdeTextPanel
{
  /// <summary>Gets or sets the panel text on the UI thread.</summary>
  string Text { get; set; }
}
