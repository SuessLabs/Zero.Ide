// Copyright Xeno Innovations, Inc. 2026
// See the LICENSE file in the project root for more information.

//
// Platform.cs
//
// Author:
//       Damian Suess
//       Michael Hutchinson <mhutch@xamarin.com>
//
// Copyright (c) 2026 Xeno Innovations, Inc. (http://xenoinnovations.com)
// Copyright (c) 2011 Xamarin Inc. (http://xamarin.com)
//
// Permission is hereby granted, free of charge, to any person obtaining a copy
// of this software and associated documentation files (the "Software"), to deal
// in the Software without restriction, including without limitation the rights
// to use, copy, modify, merge, publish, distribute, sublicense, and/or sell
// copies of the Software, and to permit persons to whom the Software is
// furnished to do so, subject to the following conditions:
//
// The above copyright notice and this permission notice shall be included in
// all copies or substantial portions of the Software.
//
// THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR
// IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY,
// FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE
// AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER
// LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM,
// OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN
// THE SOFTWARE.
using System;
using System.Collections.Generic;
using System.Diagnostics.Contracts;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading.Tasks;

namespace Zero.Ide.Core;

[Serializable]
public readonly struct FilePath : IComparable<FilePath>, IComparable, IEquatable<FilePath>
{
  public static readonly FilePath Empty = new(string.Empty);
  public static readonly FilePath Null = new(null);
  public static readonly StringComparer PathComparer = (OperatingSystem.IsWindows() || OperatingSystem.IsMacOS()) ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal;
  public static readonly StringComparison PathComparison = (OperatingSystem.IsWindows() || OperatingSystem.IsMacOS()) ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;

  private const int PATHMAX = 4096 + 1;

  private static readonly char[] InvalidFileNameChars = Path.GetInvalidFileNameChars();
  private static readonly char[] InvalidPathChars = Path.GetInvalidPathChars();
  private readonly string? _fileName;

  public FilePath() => _fileName = null;

  public FilePath(string? name)
  {
    if (name != null &&
        name.Length > 6 &&
        name[0] == 'f' && name.StartsWith("file://", StringComparison.Ordinal))
    {
      name = new Uri(name).LocalPath;
    }

    _fileName = name;
  }

  /// <summary>
  ///   Returns a path in standard form, which can be used to be compared
  ///   for equality with other canonical paths. It is similar to FullPath,
  ///   but unlike FullPath, the directory "/a/b" is considered equal to "/a/b/"
  /// </summary>
  public FilePath CanonicalPath
  {
    get
    {
      if (_fileName == null)
        return FilePath.Null;

      if (_fileName.Length == 0)
        return FilePath.Empty;

      string fp = Path.GetFullPath(_fileName);
      if (fp.Length > 0)
      {
        if (fp[fp.Length - 1] == Path.DirectorySeparatorChar)
          return fp.TrimEnd(Path.DirectorySeparatorChar);

        if (fp[fp.Length - 1] == Path.AltDirectorySeparatorChar)
          return fp.TrimEnd(Path.AltDirectorySeparatorChar);
      }

      return fp;
    }
  }

  public string? Extension => Path.GetExtension(_fileName);

  public string? FileName => Path.GetFileName(_fileName);

  public string? FileNameWithoutExtension => Path.GetFileNameWithoutExtension(_fileName);

  public FilePath FullPath => new(!string.IsNullOrEmpty(_fileName)
    ? Path.GetFullPath(_fileName)
    : string.Empty);

  public bool IsAbsolute => Path.IsPathRooted(_fileName);

  public bool IsDirectory => Directory.Exists(FullPath);

  public bool IsEmpty => _fileName != null && _fileName.Length == 0;

  public bool IsNotNull => _fileName != null;

  public bool IsNull => _fileName == null;

  public bool IsNullOrEmpty => string.IsNullOrEmpty(_fileName);

  public FilePath ParentDirectory => new FilePath(Path.GetDirectoryName(_fileName));

  /// <summary>Builds a path by combining all provided path sections.</summary>
  [Pure]
  public static FilePath Build(params string[] paths) => Empty.Combine(paths);

  [Pure]
  public static FilePath Build(string path) => Empty.Combine(path);

  [Pure]
  public static FilePath Build(string path1, string path2)
  {
    ArgumentNullException.ThrowIfNull(path2);
    return Empty.Combine(path1, path2);
  }

  [Pure]
  public static FilePath GetCommonRootPath(IEnumerable<FilePath> paths)
  {
    FilePath root = FilePath.Null;
    foreach (FilePath p in paths)
    {
      if (root.IsNull)
        root = p;
      else if (root == p)
        continue;
      else if (root.IsChildPathOf(p))
        root = p;
      else
      {
        while (!root.IsNullOrEmpty && !p.IsChildPathOf(root))
          root = root.ParentDirectory;
      }
    }

    return root;
  }

  public static char[] GetInvalidFileNameChars() => (char[])InvalidFileNameChars.Clone();

  public static char[] GetInvalidPathChars() => (char[])InvalidPathChars.Clone();

  public static implicit operator FilePath(string? name) => new FilePath(name);

  public static implicit operator string?(FilePath filePath) => filePath._fileName;

  public static bool operator !=(FilePath name1, FilePath name2) => !(name1 == name2);

  public static bool operator ==(FilePath name1, FilePath name2)
  {
    return PathComparer.Equals(name1._fileName, name2._fileName);
  }

  public FilePath ChangeExtension(string ext)
  {
    return Path.ChangeExtension(_fileName, ext);
  }

  /// <summary>Returns a file path with the name changed to the provided name, but keeping the extension.</summary>
  /// <returns>The new file path</returns>
  /// <param name="newName">New file name</param>
  [Pure]
  public FilePath ChangeName(string newName)
  {
    return ParentDirectory.Combine(newName) + Extension;
  }

  [Pure]
  public FilePath Combine(params FilePath[] paths)
  {
    var path = _fileName
      ?? throw new InvalidOperationException("Cannot combine paths with a null path.");

    foreach (FilePath p in paths)
    {
      ArgumentNullException.ThrowIfNull(p._fileName, "path2");
      path = Path.Combine(path, p._fileName);
    }

    return new FilePath(path);
  }

  [Pure]
  public FilePath Combine(FilePath path)
  {
    ArgumentNullException.ThrowIfNull(_fileName, "path1");
    ArgumentNullException.ThrowIfNull(path._fileName, "path2");
    return new FilePath(Path.Combine(_fileName, path._fileName));
  }

  [Pure]
  public FilePath Combine(FilePath path1, FilePath path2)
  {
    ArgumentNullException.ThrowIfNull(_fileName, nameof(path1));
    ArgumentNullException.ThrowIfNull(path1._fileName, nameof(path2));
    ArgumentNullException.ThrowIfNull(path2._fileName, "path3");
    return new FilePath(Path.Combine(_fileName, path1._fileName, path2._fileName));
  }

  [Pure]
  public FilePath Combine(params string[] paths)
  {
    var suffix = Path.Combine(paths);
    ArgumentNullException.ThrowIfNull(_fileName, "path1");
    return new FilePath(Path.Combine(_fileName, suffix));
  }

  [Pure]
  public FilePath Combine(string path)
  {
    ArgumentNullException.ThrowIfNull(_fileName, "path1");
    return new FilePath(Path.Combine(_fileName, path));
  }

  [Pure]
  public FilePath Combine(string path1, string path2)
  {
    ArgumentNullException.ThrowIfNull(_fileName, nameof(path1));
    return new FilePath(Path.Combine(_fileName, path1, path2));
  }

  public int CompareTo(FilePath filePath)
  {
    return PathComparer.Compare(_fileName, filePath._fileName);
  }

  public void Delete()
  {
    if (_fileName is null)
      return;

    // Ensure that this file/directory and all children are writable
    MakeWritable(true);

    // Also ensure the directory containing this file/directory is writable,
    // otherwise we will not be able to delete it
    ParentDirectory.MakeWritable(false);

    if (Directory.Exists(_fileName))
      Directory.Delete(_fileName, true);
    else if (File.Exists(_fileName))
      File.Delete(_fileName);
  }

  public Task DeleteAsync()
  {
    return Task.Run((System.Action)Delete);
  }

  public override bool Equals(object? obj) => obj is FilePath filePath && this == filePath;

  public bool Equals(FilePath other)
  {
    return this == other;
  }

  public override int GetHashCode()
  {
    if (_fileName == null)
      return 0;
    return PathComparer.GetHashCode(_fileName);
  }

  [Pure]
  public bool HasExtension(string extension)
  {
    return _fileName is not null
      && _fileName.Length > extension.Length
      && _fileName.EndsWith(extension, StringComparison.OrdinalIgnoreCase)
      && _fileName[_fileName.Length - extension.Length - 1] != Path.PathSeparator;
  }

  [Pure]
  public bool IsChildPathOf(FilePath basePath)
  {
    if (_fileName is null || string.IsNullOrEmpty(basePath._fileName))
      return false;

    bool startsWith = _fileName.StartsWith(basePath._fileName, PathComparison);

    if (startsWith && basePath._fileName[basePath._fileName.Length - 1] != Path.DirectorySeparatorChar)
    {
      // If the last character isn't a path separator character, check whether the string we're searching in
      // has more characters than the string we're looking for then check the character.
      // Otherwise, if the path lengths are equal, we return false.
      if (_fileName.Length > basePath._fileName.Length)
        startsWith &= _fileName[basePath._fileName.Length] == Path.DirectorySeparatorChar;
      else
        startsWith = false;
    }

    return startsWith;
  }

  public void MakeWritable()
  {
    MakeWritable(false);
  }

  public void MakeWritable(bool recurse)
  {
    if (_fileName is null)
      return;

    if (Directory.Exists(_fileName))
    {
      try
      {
        var info = new DirectoryInfo(_fileName);
        info.Attributes &= ~FileAttributes.ReadOnly;
      }
      catch
      {
      }

      if (recurse)
      {
        foreach (var sub in Directory.GetFileSystemEntries(_fileName))
        {
          ((FilePath)sub).MakeWritable(recurse);
        }
      }
    }
    else if (File.Exists(_fileName))
    {
      try
      {
        // Try/catch is to work around a mono bug where dangling symlinks
        // blow up when you call SetFileAttributes. Just ignore this case
        // until mono 2.10.7/8 is released which fixes it.
        var info = new FileInfo(_fileName);
        info.Attributes &= ~FileAttributes.ReadOnly;
      }
      catch
      {
      }
    }
  }

  /*
  /// <summary>Resolves the current path to an absolute path, resolving symbolic links when supported by the platform.</summary>
  /// <remarks>On Windows, returns <see cref="Path.GetFullPath(string)" />. On non-Windows systems, attempts to
  /// resolve links via <c>realpath</c> and falls back to <see cref="Path.GetFullPath(string)" /> if resolution
  /// fails.</remarks>
  /// <returns>A fully qualified path. On non-Windows systems, returns the canonical resolved path when available; otherwise
  /// returns the fully qualified path.</returns>
  public FilePath ResolveLinks()
  {
    var path = _fileName;
    ArgumentNullException.ThrowIfNull(path);
    if (OperatingSystem.IsWindows())
    {
      return Path.GetFullPath(path);
    }

    IntPtr buffer = IntPtr.Zero;
    try
    {
      buffer = Marshal.AllocHGlobal(PATHMAX);
      var result = OperatingSystem.IsMacOS()
        ? RealPathMacOS(path, buffer)
        : RealPathUnix(path, buffer);

      return result == IntPtr.Zero
        ? Path.GetFullPath(path)
        : Marshal.PtrToStringAuto(buffer);
    }
    finally
    {
      if (buffer != IntPtr.Zero)
        Marshal.FreeHGlobal(buffer);
    }
  }
  */

  public FilePath ToAbsolute(FilePath basePath)
  {
    if (IsAbsolute)
      return FullPath;
    else
      return Combine(basePath, this).FullPath;
  }

  // TODO: Add ToRelative function
  ////public FilePath ToRelative(FilePath basePath)
  ////{
  ////  return FileService.AbsoluteToRelativePath(basePath, _fileName);
  ////}

  public override string ToString()
  {
    return _fileName ?? string.Empty;
  }

  int IComparable.CompareTo(object? obj) =>
    obj is FilePath filePath ? CompareTo(filePath) : -1;

  /*
  [DllImport("libSystem.dylib", EntryPoint = "realpath")]
  private static extern IntPtr RealPathMacOS(string path, IntPtr buffer);

  [DllImport("libc", EntryPoint = "realpath")]
  private static extern IntPtr RealPathUnix(string path, IntPtr buffer);
  */
}

public static class FilePathUtil
{
  public static FilePath[] ToFilePathArray(this string[] paths)
  {
    var array = new FilePath[paths.Length];
    for (int n = 0; n < paths.Length; n++)
      array[n] = paths[n];
    return array;
  }

  public static IEnumerable<string> ToPathStrings(this IEnumerable<FilePath> paths)
  {
    foreach (FilePath p in paths)
      yield return p.ToString();
  }

  public static string[] ToStringArray(this FilePath[] paths)
  {
    string[] array = new string[paths.Length];
    for (int n = 0; n < paths.Length; n++)
      array[n] = paths[n].ToString();

    return array;
  }
}
