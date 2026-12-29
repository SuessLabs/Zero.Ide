// Copyright Xeno Innovations, Inc. 2026
// See the LICENSE file in the project root for more information.

using System;

namespace Zero.Ide.Services.Updates;

/// <summary>Describes a published IDE installer and its verification metadata.</summary>
/// <param name="Version">Version parsed from the installer file name.</param>
/// <param name="AssetName">Published installer file name.</param>
/// <param name="InstallerUri">Release asset address for the installer.</param>
/// <param name="Size">Expected installer length in bytes.</param>
/// <param name="Sha256">Published SHA-256 digest, or null when a checksum file is required.</param>
/// <param name="ChecksumsUri">Optional release asset containing installer checksums.</param>
public sealed record IdeUpdate(string Version, string AssetName, Uri InstallerUri, long Size, string? Sha256, Uri? ChecksumsUri);
