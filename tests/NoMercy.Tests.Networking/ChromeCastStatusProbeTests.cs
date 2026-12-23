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

using NoMercy.Networking.Cast;
using Sharpcaster.Models.ChromecastStatus;
using Xunit;

namespace NoMercy.Tests.Networking;

// 2026-11-30: a stale pooled socket kept the pre-launch GET_STATUS waiting ~30 s, so a woken
// TV came up after the web sender had given up. A probe now gives up within StatusProbeTimeout.
public sealed class ChromeCastStatusProbeTests
{
    [Fact]
    public async Task ProbeStatusAsync_ASocketThatNeverAnswers_GivesUp()
    {
        TaskCompletionSource<ChromecastStatus?> never = new();

        Task probe = ChromeCastService.ProbeStatusAsync(() => never.Task);
        Task firstToEnd = await Task.WhenAny(probe, Task.Delay(TestDeadlines.SafetyNet));

        firstToEnd.Should().BeSameAs(probe, "the probe must give up by itself");
        Exception? failure = await Record.ExceptionAsync(() => probe);
        failure.Should().BeOfType<TimeoutException>();
    }

    [Fact]
    public void StatusProbeTimeout_IsAFewSeconds()
    {
        ChromeCastService.StatusProbeTimeout.Should().BeLessThanOrEqualTo(TimeSpan.FromSeconds(5));
    }
}
