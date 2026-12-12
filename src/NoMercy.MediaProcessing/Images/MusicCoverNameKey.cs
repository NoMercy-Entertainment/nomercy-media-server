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
using System.Text;

namespace NoMercy.MediaProcessing.Images;

/// <summary>
/// Names album and artist cover files with a keyed hash of their id, so that a
/// stranger who knows a MusicBrainz id cannot ask the server whether it holds
/// that album. The secret is per server and never leaves it.
/// </summary>
public sealed class MusicCoverNameKey(byte[] secret)
{
    private const int SecretBytes = 32;

    public static bool IsGuessable(string slug) =>
        slug.StartsWith("album-", StringComparison.Ordinal)
        || slug.StartsWith("artist-", StringComparison.Ordinal);

    /// <summary>
    /// The file name (without extension) for a slug. Album and artist slugs are
    /// hashed. Other slugs (playlists) are random already and stay as they are.
    /// </summary>
    public string NameFor(string slug)
    {
        if (!IsGuessable(slug))
            return slug;

        byte[] hash = HMACSHA256.HashData(secret, Encoding.UTF8.GetBytes(slug));
        return Convert.ToHexStringLower(hash.AsSpan(0, 16));
    }

    public static MusicCoverNameKey LoadOrCreate(string path)
    {
        if (File.Exists(path))
        {
            byte[] existing = File.ReadAllBytes(path);
            if (existing.Length >= SecretBytes)
                return new(existing);
        }

        byte[] created = RandomNumberGenerator.GetBytes(SecretBytes);
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        File.WriteAllBytes(path, created);
        return new(created);
    }
}
