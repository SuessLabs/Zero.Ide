// Copyright Xeno Innovations, Inc. 2026
// See the LICENSE file in the project root for more information.

namespace Zero.Ide.Services.Updates;

/// <summary>Identifies a downloaded installer and the digest used to verify it.</summary>
/// <param name="Path">Local path to the verified installer.</param>
/// <param name="Sha256">Expected SHA-256 digest of the installer.</param>
public sealed record DownloadedUpdate(string Path, string Sha256);
