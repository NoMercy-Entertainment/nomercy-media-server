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

using NoMercy.Launcher.Views;
using Xunit;

namespace NoMercy.Tests.Launcher.Views;

public sealed class LogTailFollowerTests
{
    [Fact]
    public void OnScrolled_UserScrollsUpWhileLinesArrive_ReleasesThePin()
    {
        LogTailFollower follower = new();

        follower.OnScrolled(
            offsetDelta: -120,
            extentDelta: 20,
            offset: 880,
            viewport: 400,
            extent: 1520
        );

        follower.Following.Should().BeFalse();
    }

    [Fact]
    public void OnScrolled_UserScrollsUpWithNoNewLines_ReleasesThePin()
    {
        LogTailFollower follower = new();

        follower.OnScrolled(
            offsetDelta: -300,
            extentDelta: 0,
            offset: 700,
            viewport: 400,
            extent: 1400
        );

        follower.Following.Should().BeFalse();
    }

    [Fact]
    public void OnScrolled_NewLinesGrowTheExtentWhileReleased_StaysReleased()
    {
        LogTailFollower follower = new();
        follower.OnScrolled(-300, 0, 700, 400, 1400);

        follower.OnScrolled(0, 40, 700, 400, 1440);

        follower.Following.Should().BeFalse();
    }

    [Fact]
    public void OnScrolled_UserScrollsPartlyBackDown_StaysReleased()
    {
        LogTailFollower follower = new();
        follower.OnScrolled(-300, 0, 700, 400, 1400);

        follower.OnScrolled(100, 0, 800, 400, 1400);

        follower.Following.Should().BeFalse();
    }

    [Fact]
    public void OnScrolled_UserScrollsBackToTheBottom_PinsAgain()
    {
        LogTailFollower follower = new();
        follower.OnScrolled(-300, 0, 700, 400, 1400);

        follower.OnScrolled(300, 0, 1000, 400, 1400);

        follower.Following.Should().BeTrue();
    }

    [Fact]
    public void OnScrolled_FollowingAndANewLineGrowsTheExtent_StaysPinned()
    {
        LogTailFollower follower = new();

        follower.OnScrolled(0, 20, 0, 400, 420);

        follower.Following.Should().BeTrue();
    }

    [Fact]
    public void OnScrolled_AutoScrollSettlesAtTheBottom_StaysPinned()
    {
        LogTailFollower follower = new();

        follower.OnScrolled(
            offsetDelta: 20,
            extentDelta: 20,
            offset: 1020,
            viewport: 400,
            extent: 1420
        );

        follower.Following.Should().BeTrue();
    }
}
