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
using Moq;
using NoMercy.Authorization;
using NoMercy.Kit.Own;
using NoMercy.OpticalMedia.Drives;
using NoMercy.Pages.Dashboard.Actions;
using NoMercy.Pages.Dashboard.Admin;
using Xunit;

namespace NoMercy.Tests.Pages.Dashboard;

[Trait("Category", "Unit")]
public sealed class RipperDataTests
{
    private static RipperPageController Page(IRipperDiscs discs, params string[] rights) =>
        new(Mock.Of<IDriveMonitor>(), Mock.Of<IRipperWrites>(), discs)
        {
            ControllerContext = DashboardPages.As(rights),
        };

    private static Mock<IRipperDiscs> Matches()
    {
        Mock<IRipperDiscs> discs = new();
        discs
            .Setup(value => value.Candidates(It.IsAny<CancellationToken>()))
            .ReturnsAsync([
                new DiscCandidateRow("D:", "tmdb-1", "movie", "Alpha Film", 1999, 0.4),
                new DiscCandidateRow("D:", "tmdb-2", "tv", "Beta Show", null, 0.9),
            ]);

        return discs;
    }

    [Fact]
    public async Task Candidates_OpticalUseRight_ListsTheBestMatchFirstWithItsDetails()
    {
        NMDataTable? table = await Page(Matches().Object, MediaPermissionKeys.OpticalUse)
            .Candidates(null);

        DashboardPages.Column(table, "title").Should().Equal("Beta Show", "Alpha Film");
        DashboardPages.Column(table, "type").Should().Equal("tv", "movie");
        DashboardPages.Column(table, "drive").Should().Equal("D:", "D:");
    }

    [Fact]
    public async Task Candidates_SortedByTitle_FollowsTheCallersOrder()
    {
        NMDataTable? table = await Page(Matches().Object, MediaPermissionKeys.OpticalUse)
            .Candidates(new() { Key = "title", Descending = false });

        DashboardPages.Column(table, "title").Should().Equal("Alpha Film", "Beta Show");
    }

    [Fact]
    public async Task Candidates_NoOpticalUseRight_ReturnsNothing()
    {
        (await Page(Matches().Object).Candidates(null)).Should().BeNull();
    }
}
