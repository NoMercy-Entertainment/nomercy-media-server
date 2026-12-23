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

using FluentAssertions;
using NoMercy.PluginSdk;
using Xunit;

namespace NoMercy.Tests.Plugins;

[Trait("Category", "Unit")]
public class PluginDeadlineTests
{
    [Fact]
    public void WorkInTime_IsDoneWhenRunReturns()
    {
        bool done = false;

        PluginDeadline.Run(() => done = true, TestDeadlines.SafetyNet, "startup");

        done.Should().BeTrue();
    }

    [Fact]
    public void AFailureOfTheWork_ReachesTheCallerAsItWasThrown()
    {
        Action run = () =>
            PluginDeadline.Run(
                () => throw new InvalidOperationException("no database"),
                TestDeadlines.SafetyNet,
                "startup"
            );

        run.Should().Throw<InvalidOperationException>().WithMessage("no database");
    }

    [Fact]
    public void WorkThatHangs_IsLeftBehindAtTheDeadline()
    {
        using ManualResetEventSlim over = new();
        Action run = () =>
            PluginDeadline.Run(() => over.Wait(), TimeSpan.FromMilliseconds(50), "startup");

        run.Should().Throw<TimeoutException>().WithMessage("*did not finish its startup*");
        over.Set();
    }
}
