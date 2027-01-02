// Copyright Xeno Innovations, Inc. 2026
// See the LICENSE file in the project root for more information.

using System;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Threading.Tasks;
using Avalonia.Platform.Storage;

namespace Zero.Ide.Services.Editor;

/// <summary>Reads editor snapshots and checks for conflicting disk changes before replacing files.</summary>
internal static class EditorFile
{
  /// <summary>Reads a storage file and detects its text encoding.</summary>
  /// <param name="file">Storage file to read.</param>
  /// <returns>The decoded text, detected encoding and SHA-256 hash of the original bytes.</returns>
  internal static async Task<(string Text, Encoding Encoding, byte[] ContentsHash)> ReadAsync(IStorageFile file)
  {
    await using var stream = await file.OpenReadAsync();
    using var buffer = new MemoryStream();
    await stream.CopyToAsync(buffer);
    var contentsHash = SHA256.HashData(buffer.GetBuffer().AsSpan(0, (int)buffer.Length));

    buffer.Position = 0;
    using var reader = new StreamReader(buffer, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
    var text = await reader.ReadToEndAsync();
    return (text, reader.CurrentEncoding, contentsHash);
  }

  /// <summary>Computes a baseline for detecting concurrent writes.</summary>
  /// <param name="path">Local file path.</param>
  /// <returns>The file's SHA-256 hash, or null when the file does not exist.</returns>
  internal static async Task<byte[]?> ReadHashAsync(string path)
  {
    try
    {
      await using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 4096, FileOptions.Asynchronous);
      return await SHA256.HashDataAsync(stream);
    }
    catch (FileNotFoundException)
    {
      return null;
    }
  }

  /// <summary>Writes through a temporary file while preserving symbolic links and checking the original contents.</summary>
  /// <param name="path">Local file path.</param>
  /// <param name="text">Document text to encode.</param>
  /// <param name="encoding">Encoding to preserve when writing the file.</param>
  /// <param name="expectedHash">Expected digest of the original bytes, or null to check for changes during this write.</param>
  /// <returns>The SHA-256 hash of the bytes written.</returns>
  /// <exception cref="IOException">The destination changed since the expected snapshot was read.</exception>
  internal static async Task<byte[]> WriteAsync(string path, string text, Encoding encoding, byte[]? expectedHash)
  {
    // Keep existing symbolic links in place when replacing their contents.
    var destination = new FileInfo(path);
    if (destination.LinkTarget is not null)
      path = destination.ResolveLinkTarget(returnFinalTarget: true)!.FullName;

    var temporary = Path.Combine(Path.GetDirectoryName(path)!, $".{Guid.NewGuid():N}.tmp");
    var previousHash = expectedHash ?? await ReadHashAsync(path);
    var stream = new FileStream(temporary, FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None, 4096, FileOptions.Asynchronous);
    try
    {
      byte[] newHash;
      await using (stream)
      {
        var strictEncoding = (Encoding)encoding.Clone();
        strictEncoding.EncoderFallback = EncoderFallback.ExceptionFallback;
        await using (var writer = new StreamWriter(stream, strictEncoding, leaveOpen: true))
          await writer.WriteAsync(text);

        stream.Position = 0;
        newHash = await SHA256.HashDataAsync(stream);
      }

      await ReplaceAsync(temporary, path, previousHash);
      return newHash;
    }
    finally
    {
      File.Delete(temporary);
    }
  }

  /// <summary>Rechecks the destination before committing a prepared file.</summary>
  /// <param name="temporary">Prepared file in the destination directory.</param>
  /// <param name="path">Local file path.</param>
  /// <param name="previousHash">Previous digest, or null if the destination did not exist.</param>
  /// <returns>A task that completes after the destination is created or replaced.</returns>
  private static async Task ReplaceAsync(string temporary, string path, byte[]? previousHash)
  {
    var currentHash = await ReadHashAsync(path);
    if ((previousHash is null) != (currentHash is null) ||
        (previousHash is not null && !previousHash.AsSpan().SequenceEqual(currentHash)))
      throw new IOException($"'{Path.GetFileName(path)}' changed on disk. Save As to keep your edits in a different file, or reopen the file to read the disk version.");

    if (currentHash is null)
    {
      File.Move(temporary, path);
      return;
    }

    if ((File.GetAttributes(path) & FileAttributes.ReadOnly) != 0)
      throw new UnauthorizedAccessException($"'{Path.GetFileName(path)}' is read-only.");

    if (OperatingSystem.IsWindows())
      File.Replace(temporary, path, destinationBackupFileName: null);
    else
    {
      File.SetUnixFileMode(temporary, File.GetUnixFileMode(path));
      File.Move(temporary, path, overwrite: true);
    }
  }
}
