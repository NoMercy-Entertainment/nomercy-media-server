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

namespace NoMercy.Api.Services;

/// <summary>Server-wide settings of the watch items call, read from the configuration store on every use.</summary>
public class WatchItemsSettings(IConfigurationStore configurationStore)
{
    public const string PartSizeKey = "watch.items.part_size";
    public const int DefaultPartSize = 20;

    /// <summary>How many playlist items one answer of the watch items call holds.</summary>
    public virtual int PartSize
    {
        get
        {
            string? stored = configurationStore.GetValue(PartSizeKey);
            if (int.TryParse(stored, CultureInfo.InvariantCulture, out int size) && size > 0)
                return size;

            return DefaultPartSize;
        }
    }
}
