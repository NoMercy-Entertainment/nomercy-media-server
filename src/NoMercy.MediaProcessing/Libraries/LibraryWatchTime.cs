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

using System.Globalization;
using NoMercyQueue.Core.Interfaces;

namespace NoMercy.MediaProcessing.Libraries;

/// <summary>When this server last watched its libraries, kept in the configuration store.</summary>
public sealed class LibraryWatchTime(
    IConfigurationStore configurationStore,
    TimeProvider? clock = null
)
{
    public const string LastWatchedKey = "library.watch.last_watched_at";
    public const string HeartbeatMinutesKey = "library.watch.heartbeat_minutes";
    public const string ScanMarginMinutesKey = "library.watch.scan_margin_minutes";

    public const int DefaultHeartbeatMinutes = 5;

    // A NAS stamps folders with its own clock.
    public const int DefaultScanMarginMinutes = 10;

    private readonly TimeProvider _clock = clock ?? TimeProvider.System;

    public TimeSpan Heartbeat =>
        TimeSpan.FromMinutes(ReadMinutes(HeartbeatMinutesKey, DefaultHeartbeatMinutes));

    /// <summary>Null when nothing is stored yet: the scan then has to open every folder.</summary>
    public DateTime? ScanChangesSince() =>
        DateTime.TryParse(
            configurationStore.GetValue(LastWatchedKey),
            CultureInfo.InvariantCulture,
            DateTimeStyles.RoundtripKind,
            out DateTime lastWatched
        )
            ? lastWatched.AddMinutes(-ReadMinutes(ScanMarginMinutesKey, DefaultScanMarginMinutes))
            : null;

    public void Record() =>
        configurationStore.SetValue(
            LastWatchedKey,
            _clock.GetUtcNow().UtcDateTime.ToString("O", CultureInfo.InvariantCulture)
        );

    private int ReadMinutes(string key, int fallback) =>
        int.TryParse(configurationStore.GetValue(key), out int minutes) && minutes >= 1
            ? minutes
            : fallback;
}
