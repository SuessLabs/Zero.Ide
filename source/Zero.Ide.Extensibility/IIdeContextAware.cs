// Copyright Xeno Innovations, Inc. 2026
// See the LICENSE file in the project root for more information.

namespace Zero.Ide.Extensibility;

/// <summary>Optional contract for status bar controls that need IDE services.</summary>
public interface IIdeContextAware
{
  /// <summary>Called once on the UI thread before the control joins its window.</summary>
  /// <param name="context">The window's services for commands, panels, and subscriptions.</param>
  void Initialize(IIdeExtensionContext context);
}
