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

namespace NoMercy.Api.Components.Player;

// Past this share of an item the watch page starts the next item fresh. 90 is what the players use today.
public class WatchResumeSettings(IConfigurationStore configurationStore)
{
    public const string RolloverPercentKey = "watch.resume.rollover_percent";

    public const int DefaultRolloverPercent = 90;
    private const int MinRolloverPercent = 1;
    private const int MaxRolloverPercent = 100;

    public int RolloverPercent
    {
        get
        {
            if (
                int.TryParse(configurationStore.GetValue(RolloverPercentKey), out int parsed)
                && parsed >= MinRolloverPercent
                && parsed <= MaxRolloverPercent
            )
                return parsed;
            return DefaultRolloverPercent;
        }
    }
}
