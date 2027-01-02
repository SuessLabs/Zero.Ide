// Copyright Xeno Innovations, Inc. 2026
// See the LICENSE file in the project root for more information.

namespace Zero.Ide.Core.Models;

/// <summary>Specifies how the IDE selects its color palette.</summary>
public enum IdeTheme
{
  /// <summary>Follows the operating system's light or dark appearance.</summary>
  System,

  /// <summary>Uses the light palette regardless of the system appearance.</summary>
  Light,

  /// <summary>Uses the dark palette regardless of the system appearance.</summary>
  Dark,

  /// <summary>Uses the Cool Slate palette with dark theme defaults.</summary>
  CoolSlate,
}
