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

using NoMercy.Rune.Realtime;

namespace NoMercy.Realtime.Users;

/// <summary>The last sent change of each synced setting, per user, as the stamped envelope the user room heard.</summary>
public sealed class SyncedSettings
{
    private readonly Dictionary<Guid, Dictionary<string, Envelope>> _latest = [];
    private readonly Lock _lock = new();

    public void Keep(Guid userId, string name, Envelope sent)
    {
        lock (_lock)
        {
            if (!_latest.TryGetValue(userId, out Dictionary<string, Envelope>? settings))
                _latest[userId] = settings = new(StringComparer.Ordinal);

            // Two changes can finish out of order; the higher version is the newer value.
            if (settings.TryGetValue(name, out Envelope? kept) && kept.Version >= sent.Version)
                return;

            settings[name] = sent;
        }
    }

    /// <summary>The latest change of each setting sent after version <paramref name="seen"/>, oldest first.</summary>
    public IReadOnlyList<Envelope> Since(Guid userId, long seen)
    {
        lock (_lock)
        {
            if (!_latest.TryGetValue(userId, out Dictionary<string, Envelope>? settings))
                return [];

            return settings
                .Values.Where(sent => sent.Version > seen)
                .OrderBy(sent => sent.Version)
                .ToList();
        }
    }
}
