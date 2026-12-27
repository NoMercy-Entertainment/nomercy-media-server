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

using NoMercyQueue.Core.Interfaces;

namespace NoMercy.MediaProcessing.Libraries;

/// <summary>Limits for a library's auto-refresh interval (stored in minutes).</summary>
public class LibraryAutoRefreshSettings(IConfigurationStore configurationStore)
{
    public const string MinMinutesKey = "library.auto_refresh.min_minutes";
    public const string MaxMinutesKey = "library.auto_refresh.max_minutes";

    // Libraries are created with a 30 minute interval, so a low floor would rescan every
    // NAS-backed library twice an hour. One day is the floor until a client sets it.
    public const int DefaultMinMinutes = 1440;
    public const int DefaultMaxMinutes = 10080;

    public const string StartDelayMinutesKey = "library.auto_refresh.start_delay_minutes";
    public const int DefaultStartDelayMinutes = 60;

    /// <summary>How long the server runs before an overdue full scan starts.</summary>
    public TimeSpan StartDelay =>
        TimeSpan.FromMinutes(ReadInt(StartDelayMinutesKey, DefaultStartDelayMinutes));

    public int MinMinutes => ReadInt(MinMinutesKey, DefaultMinMinutes);

    public int MaxMinutes => Math.Max(MinMinutes, ReadInt(MaxMinutesKey, DefaultMaxMinutes));

    /// <returns>The interval to use, or null when the library has none (zero or less).</returns>
    public TimeSpan? Resolve(int storedMinutes)
    {
        if (storedMinutes <= 0)
            return null;

        return TimeSpan.FromMinutes(Math.Clamp(storedMinutes, MinMinutes, MaxMinutes));
    }

    private int ReadInt(string key, int fallback)
    {
        string? raw = configurationStore.GetValue(key);
        return (int.TryParse(raw, out int parsed) && parsed >= 1) switch
        {
            true => parsed,
            false => fallback,
        };
    }
}
