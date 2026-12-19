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
using NoMercy.Authorization;
using NoMercy.Database;
using NoMercy.Database.Models.Libraries;
using NoMercy.Kit.Own;
using NoMercy.Pages.Dashboard.Admin;
using NoMercy.Tests.Database.Queries.Budget;
using Xunit;

namespace NoMercy.Tests.Pages.Dashboard;

/// <summary>The page of one inbox item: its row and the titles the scan proposed for it.</summary>
[Trait("Category", "Unit")]
public sealed class InboxDetailPageTests
{
    private static readonly Ulid Wanted = Ulid.NewUlid();
    private static readonly Ulid Decoy = Ulid.NewUlid();

    private static readonly BudgetDatabase Database = new(movies: 0, shows: 0, extra: Seed);

    private static void Seed(MediaContext context)
    {
        Ulid driver = Ulid.NewUlid();

        context.InboxItems.AddRange(
            new InboxItem
            {
                Id = Wanted,
                SourcePath = "/incoming/made.up.film.2001.mkv",
                DriverId = driver,
                DetectedType = "movie",
                Confidence = "medium",
                Candidates =
                [
                    new()
                    {
                        Provider = "tmdb",
                        ExternalId = "9001",
                        Title = "Made Up Film",
                        Year = 2001,
                        Score = 0.9,
                    },
                    new()
                    {
                        Provider = "tmdb",
                        ExternalId = "9002",
                        Title = "Made Up Film 2",
                        Year = 2004,
                        Score = 0.4,
                    },
                ],
            },
            new InboxItem
            {
                Id = Decoy,
                SourcePath = "/incoming/other.mkv",
                DriverId = driver,
                Candidates =
                [
                    new()
                    {
                        Provider = "tmdb",
                        ExternalId = "1",
                        Title = "Other",
                        Score = 0.1,
                    },
                ],
            }
        );
    }

    private static InboxDetailPageController Page(params string[] rights) =>
        new(new(Database)) { ControllerContext = DashboardPages.As(rights) };

    [Fact]
    public async Task Item_OneId_ListsOnlyThatItem()
    {
        NMDataTable? table = await Page(MediaPermissionKeys.LibraryManage).Item(Wanted);

        DashboardPages.Ids(table).Should().Equal(Wanted.ToString());
        DashboardPages.Column(table, "source").Should().Equal("/incoming/made.up.film.2001.mkv");
    }

    [Fact]
    public async Task Candidates_OneId_ListsItsTitlesBestScoreFirst()
    {
        NMDataTable? table = await Page(MediaPermissionKeys.LibraryManage).Candidates(Wanted);

        DashboardPages.Column(table, "title").Should().Equal("Made Up Film", "Made Up Film 2");
    }

    [Fact]
    public async Task Candidates_UnknownId_ListsNothing()
    {
        NMDataTable? table = await Page(MediaPermissionKeys.LibraryManage)
            .Candidates(Ulid.NewUlid());

        table!.Rows.Should().BeEmpty();
    }

    [Fact]
    public async Task Item_CallerWithoutTheLibraryRight_GetsNoData()
    {
        (await Page(MediaPermissionKeys.DevicesManage).Item(Wanted)).Should().BeNull();
    }
}
