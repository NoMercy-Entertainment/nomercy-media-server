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
using NoMercy.Database.Queries.Dashboard;
using NoMercy.Kit.Own;
using NoMercy.Pages.Dashboard.Actions;
using NoMercy.Pages.Dashboard.Admin;
using NoMercy.Tests.Database.Queries.Budget;
using Xunit;

namespace NoMercy.Tests.Pages.Dashboard;

[Trait("Category", "Unit")]
public sealed class ContentAnalysisDataTests
{
    private static ContentAnalysisPageController Page(
        BudgetDatabase database,
        params string[] rights
    ) =>
        new(
            new VideoFileQueries(database),
            Mock.Of<IContentAnalysisRuns>(),
            DashboardPages.Settings()
        )
        {
            ControllerContext = DashboardPages.As(rights),
        };

    [Fact]
    public async Task Files_AnalysisRunRight_ListsEveryVideoFileByFilenameWithItsQuality()
    {
        using BudgetDatabase database = new(movies: 2, shows: 1);

        NMDataTable? table = await Page(database, MediaPermissionKeys.AnalysisRun).Files(null);

        DashboardSlotReads
            .ById(table, "filename")
            .Values.Should()
            .Equal("m-1001.mkv", "m-1002.mkv", "m-9000.mkv", "s-2001.mkv");
        DashboardPages.Column(table, "quality").Should().OnlyContain(quality => quality == "1080p");
    }

    [Fact]
    public async Task Files_SearchWord_KeepsOnlyTheFilesWhoseNameHoldsIt()
    {
        using BudgetDatabase database = new(movies: 2, shows: 1);

        NMDataTable? table = await Page(database, MediaPermissionKeys.AnalysisRun)
            .Files(new() { Search = "s-20" });

        DashboardPages.Column(table, "filename").Should().Equal("s-2001.mkv");
    }

    [Fact]
    public async Task Files_NoAnalysisRunRight_ReturnsNothing()
    {
        using BudgetDatabase database = new(movies: 2, shows: 1);

        (await Page(database).Files(null)).Should().BeNull();
    }
}
