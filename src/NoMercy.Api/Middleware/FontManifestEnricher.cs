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

using System.Text;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using NoMercy.Encoder.PostProcess;
using NoMercy.NmSystem.SystemCalls;
using NoMercy.Storage;

namespace NoMercy.Api.Middleware;

/// <summary>
/// Serves fonts.json files that predate the "family" key with it filled in from the
/// sibling font files, in the response only. The result is remembered per folder and
/// path while the file's size and last-write time match; the library is never written.
/// </summary>
public sealed class FontManifestEnricher
{
    internal const int MaxCachedManifests = 256;

    private readonly Lock _gate = new();
    private readonly Dictionary<(Ulid Folder, string Path), Entry> _entries = [];
    private long _clock;

    public static bool IsFontManifest(string relativePath) =>
        relativePath.Equals("fonts.json", StringComparison.OrdinalIgnoreCase)
        || relativePath.EndsWith("/fonts.json", StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// The enriched manifest bytes, or null when the file should be served as stored:
    /// nothing to fill in, too big, or not a manifest this can read.
    /// </summary>
    public byte[]? Load(IStorage storage, Ulid folderId, string relativePath)
    {
        try
        {
            long size = storage.Size(relativePath);
            if (size <= 0 || size > FontFamilyFiller.MaxManifestBytes)
                return null;

            DateTimeOffset modified = storage.LastModified(relativePath);
            (Ulid, string) key = (folderId, relativePath);
            lock (_gate)
            {
                if (
                    _entries.TryGetValue(key, out Entry? hit)
                    && hit.Size == size
                    && hit.Modified == modified
                )
                {
                    hit.LastUsed = ++_clock;
                    return hit.Bytes;
                }
            }

            byte[]? enriched = Enrich(storage, relativePath);
            Store(key, new Entry(enriched, size, modified));
            return enriched;
        }
        catch (Exception ex)
        {
            Logger.Debug(
                $"[FontManifestEnricher] '{relativePath}' served as stored ({ex.Message})"
            );
            return null;
        }
    }

    private static byte[]? Enrich(IStorage storage, string manifestPath)
    {
        string manifestText;
        using (StreamReader reader = new(storage.OpenRead(manifestPath), Encoding.UTF8))
            manifestText = reader.ReadToEnd();

        if (JToken.Parse(manifestText) is not JArray manifest)
            return null;

        return FontFamilyFiller.Fill(storage, manifestPath, manifest) switch
        {
            true => Encoding.UTF8.GetBytes(manifest.ToString(Formatting.Indented)),
            false => null,
        };
    }

    private void Store((Ulid, string) key, Entry entry)
    {
        lock (_gate)
        {
            entry.LastUsed = ++_clock;
            _entries[key] = entry;
            if (_entries.Count <= MaxCachedManifests)
                return;

            (Ulid, string) oldest = _entries.MinBy(pair => pair.Value.LastUsed).Key;
            _entries.Remove(oldest);
        }
    }

    private sealed class Entry(byte[]? bytes, long size, DateTimeOffset modified)
    {
        public byte[]? Bytes { get; } = bytes;
        public long Size { get; } = size;
        public DateTimeOffset Modified { get; } = modified;
        public long LastUsed { get; set; }
    }
}
