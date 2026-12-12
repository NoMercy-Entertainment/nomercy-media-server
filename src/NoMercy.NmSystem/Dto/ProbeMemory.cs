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
using NoMercy.NmSystem.FFProbe;

namespace NoMercy.NmSystem.Dto;

/// <summary>
/// Remembers a file's probe for as long as its size and date stay the same, so a
/// rescan of an unchanged library does not probe every file again (#735). A probe
/// that failed is never kept, so a file that could not be read is tried again.
/// </summary>
public sealed class ProbeMemory
{
    /// <summary>The memory a server run shares between its scans.</summary>
    public static ProbeMemory Shared { get; } = new();

    private readonly ConcurrentDictionary<string, Entry> _entries = new(
        StringComparer.OrdinalIgnoreCase
    );

    private readonly record struct Entry(long Size, DateTime ModifiedUtc, FfProbeData Probe);

    public FfProbeData? Recall(string path, long size, DateTime modifiedUtc) =>
        (
            _entries.TryGetValue(path, out Entry entry)
            && entry.Size == size
            && entry.ModifiedUtc == modifiedUtc
        ) switch
        {
            true => entry.Probe,
            false => null,
        };

    public void Remember(string path, long size, DateTime modifiedUtc, FfProbeData probe) =>
        _entries[path] = new(size, modifiedUtc, probe);
}
