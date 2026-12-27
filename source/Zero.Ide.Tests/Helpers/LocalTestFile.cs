// Copyright Xeno Innovations, Inc. 2026
// See the LICENSE file in the project root for more information.

using System;
using System.IO;
using Avalonia.Platform.Storage;
using Moq;

namespace Zero.Ide.Tests.Helpers;

internal static class LocalTestFile
{
  internal static Mock<IStorageFile> Create(string path)
  {
    var file = new Mock<IStorageFile>();
    file.SetupGet(f => f.Name).Returns(Path.GetFileName(path));
    file.SetupGet(f => f.Path).Returns(new Uri(path));
    file.Setup(f => f.OpenReadAsync()).ReturnsAsync(() => File.OpenRead(path));
    return file;
  }
}
