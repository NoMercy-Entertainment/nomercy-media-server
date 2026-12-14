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

namespace NoMercy.Pages.Media.Grids;

/// <summary>How many titles a recommendations page asks for.</summary>
public sealed class RecommendationsPageSettings(IConfigurationStore configurationStore)
{
    public const string TakeKey = "recommendations.page.take";

    public const int DefaultTake = 200;
    private const int MinTake = 1;
    private const int MaxTake = 1000;

    public int Take =>
        (
            int.TryParse(configurationStore.GetValue(TakeKey), out int parsed)
            && parsed is >= MinTake and <= MaxTake
        ) switch
        {
            true => parsed,
            false => DefaultTake,
        };
}
