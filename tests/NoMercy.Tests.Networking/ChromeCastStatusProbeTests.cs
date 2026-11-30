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

using System.Diagnostics;
using NoMercy.Networking.Cast;
using Sharpcaster.Models.ChromecastStatus;
using Xunit;

namespace NoMercy.Tests.Networking;

// 2026-11-30: a stale pooled socket kept the pre-launch GET_STATUS waiting ~30 s, so a woken
// TV came up after the web sender had given up. A probe now gives up within StatusProbeTimeout.
public sealed class ChromeCastStatusProbeTests
{
    [Fact(Timeout = 10000)]
    public async Task ProbeStatusAsync_ASocketThatNeverAnswers_GivesUpWithinTheProbeTimeout()
    {
        TaskCompletionSource<ChromecastStatus?> never = new();
        Stopwatch clock = Stopwatch.StartNew();

        Func<Task> probe = () => ChromeCastService.ProbeStatusAsync(() => never.Task);

        await probe.Should().ThrowAsync<TimeoutException>();
        clock
            .Elapsed.Should()
            .BeLessThan(ChromeCastService.StatusProbeTimeout + TimeSpan.FromSeconds(2));
    }

    [Fact]
    public void StatusProbeTimeout_IsAFewSeconds()
    {
        ChromeCastService.StatusProbeTimeout.Should().BeLessThanOrEqualTo(TimeSpan.FromSeconds(5));
    }
}
