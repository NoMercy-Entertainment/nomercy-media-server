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

using NoMercy.NmSystem.Domain;

namespace NoMercy.Tests.NmSystem;

public class WatchedRulesTests
{
    [Theory]
    [InlineData(false, 2849, false)]
    [InlineData(false, 2850, true)]
    [InlineData(true, 5399, false)]
    [InlineData(true, 5400, true)]
    public void IsFinished_AtTheCutoff_CountsFromTheTitleKind(
        bool isMovie,
        int timeSeconds,
        bool expected
    )
    {
        int durationSeconds = isMovie switch
        {
            true => 6000,
            false => 3000,
        };

        WatchedRules.IsFinished(isMovie, timeSeconds, durationSeconds).Should().Be(expected);
    }

    [Fact]
    public void IsFinished_UnknownDuration_IsNeverFinished()
    {
        WatchedRules.IsFinished(false, 100, 0).Should().BeFalse();
    }
}
