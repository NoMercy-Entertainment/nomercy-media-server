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

namespace NoMercy.Api.Services.Music;

/// <summary>One lock per user so rapid music commands run one at a time.</summary>
public static class MusicCommandLocks
{
    private static readonly ConcurrentDictionary<Guid, SemaphoreSlim> CommandLocks = new();

    public static SemaphoreSlim For(Guid userId) => CommandLocks.GetOrAdd(userId, _ => new(1, 1));

    public static void Remove(Guid userId)
    {
        if (CommandLocks.TryRemove(userId, out SemaphoreSlim? removedLock))
            removedLock.Dispose();
    }
}
