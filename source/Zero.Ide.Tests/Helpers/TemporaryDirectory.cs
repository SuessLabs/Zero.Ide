// Copyright Xeno Innovations, Inc. 2026
// See the LICENSE file in the project root for more information.

using System;
using System.IO;

namespace Zero.Ide.Tests.Helpers;

/// <summary>Owns the isolated add-in registry used by the test.</summary>
public class TemporaryDirectory : IDisposable
{
  /// <summary>Gets the absolute path of the registry created just for this test.</summary>
  public string Path { get; } = Directory.CreateTempSubdirectory("zero-addins-test-").FullName;

  /// <summary>Deletes the fixture, including Git objects that are read-only on Windows.</summary>
  public void Dispose()
  {
    if (OperatingSystem.IsWindows())
    {
      foreach (var file in Directory.EnumerateFiles(Path, "*", SearchOption.AllDirectories))
      {
        var attributes = File.GetAttributes(file);
        if ((attributes & FileAttributes.ReadOnly) != 0)
          File.SetAttributes(file, attributes & ~FileAttributes.ReadOnly);
      }
    }

    Directory.Delete(Path, recursive: true);
  }
}
