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

using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Text;
using NoMercy.Storage;

namespace NoMercy.Api.Services.Subtitles;

/// <summary>Builds each script's index once, and again when its size or time changes.</summary>
public sealed class SubtitleIndexStore(string cacheFolder, SubtitleWindowSettings settings)
{
    private readonly ConcurrentDictionary<string, Lazy<Task<SubtitleIndex?>>> _builds = new();

    public SubtitleWindowSettings Settings => settings;

    internal int Building => _builds.Count;

    /// <summary>Null when the file has no events section.</summary>
    /// <param name="key">Names the file on this server, whatever its content.</param>
    public async Task<SubtitleIndex?> GetAsync(
        IStorage storage,
        string key,
        string path,
        CancellationToken ct
    )
    {
        long size = storage.Size(path);
        long modified = storage.LastModified(path).UtcTicks;
        string indexPath = Path.Combine(
            cacheFolder,
            Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(key))) + ".idx"
        );
        if (SubtitleIndexFile.TryRead(indexPath, size, modified) is { } stored)
            return stored;

        // A waiter that leaves does not stop the build the others wait for.
        string flight = $"{key}|{size}|{modified}";
        Lazy<Task<SubtitleIndex?>> build = _builds.GetOrAdd(
            flight,
            _ =>
                new(() =>
                    Task.Run(() =>
                        BuildAsync(flight, key, storage, path, indexPath, size, modified)
                    )
                )
        );
        return await build.Value.WaitAsync(ct);
    }

    // The build drops its own flight: every waiter may have left before it ends.
    private async Task<SubtitleIndex?> BuildAsync(
        string flight,
        string key,
        IStorage storage,
        string path,
        string indexPath,
        long size,
        long modified
    )
    {
        try
        {
            await using Stream stream = storage.OpenRead(path);
            SubtitleIndex? index = await SubtitleIndexBuilder.BuildAsync(
                stream,
                size,
                modified,
                settings.LineBytes,
                CancellationToken.None
            );
            if (index is not null)
                SubtitleIndexFile.Write(indexPath, key, index);
            return index;
        }
        finally
        {
            _builds.TryRemove(flight, out _);
        }
    }
}
