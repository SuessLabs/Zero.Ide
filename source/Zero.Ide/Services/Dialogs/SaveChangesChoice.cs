// Copyright Xeno Innovations, Inc. 2026
// See the LICENSE file in the project root for more information.

namespace Zero.Ide.Services.Dialogs;

/// <summary>Specifies how to resolve unsaved editor changes.</summary>
public enum SaveChangesChoice
{
  /// <summary>Stop the pending operation and leave the edits intact.</summary>
  Cancel,

  /// <summary>Save the edits before continuing.</summary>
  Save,

  /// <summary>Continue without saving the edits.</summary>
  Discard,
}
