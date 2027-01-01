// Copyright Xeno Innovations, Inc. 2026
// See the LICENSE file in the project root for more information.

namespace Zero.Ide.Models;

/// <summary>Describes the build or launch status used by the editor toolbar.</summary>
public enum EditorBuildState
{
  /// <summary>No build is active and the toolbar can display the current program or debugger status.</summary>
  Idle,

  /// <summary>The compiler is building the selected target.</summary>
  Building,

  /// <summary>Build preparation or compilation failed before the program could launch.</summary>
  Failed,

  /// <summary>The build succeeded but the requested launch failed.</summary>
  RunFailed,
}
