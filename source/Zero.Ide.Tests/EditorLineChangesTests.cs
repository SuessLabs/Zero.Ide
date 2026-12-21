// Copyright Xeno Innovations, Inc. 2026
// See the LICENSE file in the project root for more information.

using Zero.Ide.Controls;

namespace Zero.Ide.Tests;

[TestClass]
public sealed class EditorLineChangesTests
{
  [TestMethod]
  public void SeparatesUnsavedChangesFromSavedChangesAndMovesMarkersWithEdits()
  {
    var changes = EditorLineChanges.Compare("first\nbody\nlast", "first\nsaved\nlast", "inserted\nfirst\nsaved\nlast");
    Assert.IsTrue(changes.IsUnsaved(1));
    Assert.IsFalse(changes.IsSaved(2));
    Assert.IsTrue(changes.IsSaved(3));
    Assert.IsFalse(changes.IsUnsaved(3));

    var saved = EditorLineChanges.Compare("first\nbody\nlast", "inserted\nfirst\nsaved\nlast", "inserted\nfirst\nsaved\nlast");
    Assert.IsTrue(saved.IsSaved(1));
    Assert.IsFalse(saved.IsUnsaved(1));
    Assert.IsTrue(saved.IsSaved(3));
  }

  [TestMethod]
  public void PreservesUnchangedLinesBetweenReplacementsAndMarksDeletionBoundaries()
  {
    const string original = "remove first\na\nb\nc\nd\ne\nremove last";
    const string edited = "a\nchanged b\nc\nchanged d\ne";
    var changes = EditorLineChanges.Compare(original, original, edited);

    Assert.IsTrue(changes.HasDeletionBefore(1));
    Assert.IsTrue(changes.IsUnsaved(2));
    Assert.IsFalse(changes.IsUnsaved(3));
    Assert.IsFalse(changes.HasDeletionBefore(3));
    Assert.IsTrue(changes.IsUnsaved(4));
    Assert.IsTrue(changes.HasDeletionBefore(6));
  }

  [TestMethod]
  public void RevertingRestoresTheCleanMargin()
  {
    var changes = EditorLineChanges.Compare("before\n", "before\n", "before\n");
    Assert.IsFalse(changes.IsSaved(1));
    Assert.IsFalse(changes.IsUnsaved(1));
    Assert.IsFalse(changes.HasDeletionBefore(1));

    var newlineOnly = EditorLineChanges.Compare("before\n", "before\n", "before");
    Assert.IsTrue(newlineOnly.IsUnsaved(1));
    Assert.IsFalse(newlineOnly.HasDeletionBefore(2));
  }
}
