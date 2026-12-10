// -----------------------------------------------------------------------------
//  Copyright (c) 2024-present NoMercy Entertainment. All rights reserved.
//
//  This file is part of NoMercy MediaServer, source-available software (NOT open
//  source). Personal use and contributions are welcome; distribution, resale,
//  relicensing, and commercial exploitation are prohibited without explicit
//  written consent. See LICENSE for full terms. Distributed WITHOUT ANY WARRANTY.
//
//  SPDX-License-Identifier: LicenseRef-NoMercy-Proprietary
// -----------------------------------------------------------------------------

using System.Security.Cryptography;

namespace NoMercy.Setup.Server;

/// <summary>
/// Provides SHA-256 file verification and checksum parsing for release assets.
/// Purely computational, with no I/O side-effects beyond reading the file bytes.
/// </summary>
public static class BinaryVerification
{
    /// <summary>
    /// Computes the SHA-256 hash of <paramref name="filePath"/> and compares it against
    /// <paramref name="expectedHex"/> (case-insensitive, hex-encoded).
    /// </summary>
    /// <returns>
    /// <c>true</c> when hashes match; <c>false</c> when they differ.
    /// </returns>
    public static async Task<bool> VerifyFileSha256Async(
        string filePath,
        string expectedHex,
        CancellationToken ct = default
    )
    {
        await using FileStream fs = new(
            filePath,
            FileMode.Open,
            FileAccess.Read,
            FileShare.Read,
            bufferSize: 81920,
            useAsync: true
        );
        return await VerifyStreamSha256Async(fs, expectedHex, ct);
    }

    /// <summary>
    /// Computes the SHA-256 hash of <paramref name="stream"/> and compares it against
    /// <paramref name="expectedHex"/> (case-insensitive, hex-encoded). Shared core behind
    /// <see cref="VerifyFileSha256Async"/> so in-memory verification (e.g. a downloaded
    /// asset that has not been staged to disk yet) reuses the same comparison instead of
    /// recomputing SHA-256 inline at the call site.
    /// </summary>
    /// <returns>
    /// <c>true</c> when hashes match; <c>false</c> when they differ.
    /// </returns>
    public static async Task<bool> VerifyStreamSha256Async(
        Stream stream,
        string expectedHex,
        CancellationToken ct = default
    )
    {
        byte[] hash = await SHA256.HashDataAsync(stream, ct);
        string actual = Convert.ToHexString(hash);
        return string.Equals(actual, expectedHex, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// Extracts the hex SHA-256 from a GitHub release-asset <c>digest</c> value of
    /// the form <c>sha256:&lt;hex&gt;</c>. GitHub computes this server-side for every
    /// asset, so it is a zero-cost integrity source already present in the release
    /// response.
    /// </summary>
    /// <returns>
    /// The bare hex digest, or <c>null</c> when the value is empty or uses an
    /// algorithm other than SHA-256.
    /// </returns>
    public static string? ExtractSha256FromDigest(string? digest)
    {
        if (string.IsNullOrWhiteSpace(digest))
            return null;

        const string prefix = "sha256:";
        return digest.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) switch
        {
            true => digest[prefix.Length..],
            false => null,
        };
    }

    /// <summary>
    /// Reads the SHA-256 out of a per-asset <c>.sha256</c> sidecar, in either form a
    /// release publishes it: the bare hex digest, or the line <c>sha256sum</c> prints,
    /// <c>"&lt;hex&gt; *&lt;filename&gt;"</c>.
    /// <para>
    /// The whole sidecar used to be taken as the digest. That holds for the bare form
    /// and fails for the other: the lyricsalign model's sidecar is a <c>sha256sum</c>
    /// line, and compared whole it could never match the file it describes, so the
    /// model would have been refused as tampered on every download.
    /// </para>
    /// </summary>
    /// <returns>
    /// The digest of <paramref name="assetName"/> when the sidecar names files; otherwise
    /// the sidecar's trimmed content, which a sidecar that is neither form then fails
    /// verification on rather than passing it.
    /// </returns>
    public static string ReadSha256Sidecar(string sidecarContent, string assetName) =>
        ParseSha256Sums(sidecarContent, assetName) ?? sidecarContent.Trim();

    /// <summary>
    /// Finds the SHA-256 for <paramref name="targetFileName"/> inside the content of a
    /// coreutils-style checksum file (e.g. yt-dlp's <c>SHA2-256SUMS</c>), where each
    /// line is <c>"&lt;hex&gt;  &lt;filename&gt;"</c>. A leading <c>'*'</c> binary marker
    /// on the filename is tolerated.
    /// </summary>
    /// <returns>The bare hex digest, or <c>null</c> when no line matches.</returns>
    public static string? ParseSha256Sums(string sumsContent, string targetFileName)
    {
        if (string.IsNullOrEmpty(sumsContent))
            return null;

        foreach (string line in sumsContent.Split('\n'))
        {
            string[] parts = line.Trim()
                .Split((char[]?)null, 2, StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length != 2)
                continue;

            string fileName = parts[1].TrimStart('*').Trim();
            if (fileName.Equals(targetFileName, StringComparison.OrdinalIgnoreCase))
                return parts[0].Trim();
        }

        return null;
    }
}
