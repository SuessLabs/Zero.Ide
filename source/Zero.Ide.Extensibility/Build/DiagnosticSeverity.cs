// Copyright Xeno Innovations, Inc. 2026
// See the LICENSE file in the project root for more information.

namespace Zero.Ide.Extensibility.Build;

/// <summary>Identifies the importance of a compiler message.</summary>
public enum DiagnosticSeverity
{
  /// <summary>Compilation cannot succeed.</summary>
  Error,

  /// <summary>A potential problem that may still allow compilation.</summary>
  Warning,

  /// <summary>An informational message.</summary>
  Information,
}
