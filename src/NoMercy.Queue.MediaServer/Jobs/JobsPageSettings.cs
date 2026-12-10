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

// How many running jobs the owner's jobs page lists at most.
public class JobsPageSettings(IConfigurationStore configurationStore)
{
    public const string ListSizeKey = "jobs.page.list_size";

    public const int DefaultListSize = 50;
    private const int MinListSize = 1;
    private const int MaxListSize = 500;

    public int ListSize
    {
        get
        {
            if (
                int.TryParse(configurationStore.GetValue(ListSizeKey), out int parsed)
                && parsed >= MinListSize
                && parsed <= MaxListSize
            )
                return parsed;
            return DefaultListSize;
        }
    }
}
