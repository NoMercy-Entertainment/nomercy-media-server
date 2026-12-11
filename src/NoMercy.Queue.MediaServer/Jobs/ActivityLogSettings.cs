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

namespace NoMercy.Queue.MediaServer.Jobs;

// The owner's activity log lives in its own table, apart from the Serilog files, with its own keep time.
public class ActivityLogSettings(IConfigurationStore configurationStore)
{
    public const string RetentionDaysKey = "activity.log.retention_days";
    public const string FeedSizeKey = "activity.log.feed_size";

    public const int DefaultRetentionDays = 30;
    public const int DefaultFeedSize = 100;

    public TimeSpan Retention =>
        TimeSpan.FromDays(ReadInt(RetentionDaysKey, DefaultRetentionDays, 1, 3650));

    public int FeedSize => ReadInt(FeedSizeKey, DefaultFeedSize, 1, 1000);

    private int ReadInt(string key, int fallback, int min, int max)
    {
        if (
            int.TryParse(configurationStore.GetValue(key), out int parsed)
            && parsed >= min
            && parsed <= max
        )
            return parsed;
        return fallback;
    }
}
