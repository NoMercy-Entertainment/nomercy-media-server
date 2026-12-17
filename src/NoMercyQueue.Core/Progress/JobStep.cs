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

namespace NoMercyQueue.Core.Progress;

/// <summary>How far a job is through a list it knows the size of: title 2 of 4, file 30 of 120.</summary>
public sealed record JobStep(int Done, int Total)
{
    private const double FullPercent = 100;

    /// <summary>The share done as a percent; null for an empty total, which has no percent.</summary>
    public double? Percent() =>
        Total switch
        {
            <= 0 => null,
            _ => Math.Clamp((double)Done / Total * FullPercent, 0, FullPercent),
        };
}
