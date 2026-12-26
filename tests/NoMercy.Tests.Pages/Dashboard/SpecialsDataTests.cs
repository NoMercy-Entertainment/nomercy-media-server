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
using Newtonsoft.Json;
using NoMercy.Authorization;
using NoMercy.Database;
using NoMercy.Database.Models.Movies;
using NoMercy.Database.Models.TvShows;
using NoMercy.Database.Queries.Dashboard;
using NoMercy.Kit.Own;
using NoMercy.Pages.Dashboard.Actions;
using NoMercy.Pages.Dashboard.Admin;
using NoMercy.Tests.Database.Queries.Budget;
using Xunit;

namespace NoMercy.Tests.Pages.Dashboard;

[Trait("Category", "Unit")]
public sealed class SpecialsDataTests
{
    private static readonly Ulid Marathon = Ulid.NewUlid();
    private static readonly Ulid Empty = Ulid.NewUlid();
    private const int NoFileFilm = 5000;
    private const int Episode = 20010;

    private static void SeedSpecials(MediaContext context)
    {
        context.Movies.Add(
            new()
            {
                Id = NoFileFilm,
                Title = "Lonely Film",
                TitleSort = "lonely film",
                ReleaseDate = new(1999, 5, 1),
            }
        );
        context.Specials.AddRange(
            new Special { Id = Marathon, Title = "Marathon" },
            new Special { Id = Empty, Title = "Empty" }
        );
        context.SpecialItems.AddRange(
            new SpecialItem
            {
                SpecialId = Marathon,
                MovieId = NoFileFilm,
                Order = 3,
            },
            new SpecialItem
            {
                SpecialId = Marathon,
                EpisodeId = Episode,
                Order = 1,
            },
            new SpecialItem
            {
                SpecialId = Marathon,
                MovieId = 1002,
                Order = 2,
            }
        );
    }

    private static BudgetDatabase Database() => new(movies: 2, shows: 1, extra: SeedSpecials);

    private static SpecialEditPageController Edit(
        BudgetDatabase database,
        params string[] rights
    ) =>
        new(new SpecialQueries(database), Mock.Of<ISpecialWrites>(), DashboardPages.Settings())
        {
            ControllerContext = DashboardPages.As(rights),
        };

    [Fact]
    public async Task Items_SpecialWithThreeTitles_ListsThemInPlayOrderWithTheirFacts()
    {
        using BudgetDatabase database = Database();

        NMDataTable? table = await Edit(database, MediaPermissionKeys.SpecialsManage)
            .Items(Marathon.ToString(), null);

        DashboardPages.Ids(table).Should().Equal("episode_20010", "movie_1002", "movie_5000");
        DashboardPages.Column(table, "title").Should().Equal("One", "Film 0002", "Lonely Film");
        DashboardPages.Column(table, "show_title").Should().Equal("Show 0001", "", "");
    }

    [Fact]
    public async Task Items_TitleWithoutAVideoFile_IsNotAvailable()
    {
        using BudgetDatabase database = Database();

        NMDataTable? table = await Edit(database, MediaPermissionKeys.SpecialsManage)
            .Items(Marathon.ToString(), null);

        DashboardSlotReads
            .ById(table, "available")
            .Should()
            .Equal(
                new Dictionary<string, string>
                {
                    ["episode_20010"] = "true",
                    ["movie_1002"] = "true",
                    ["movie_5000"] = "false",
                }
            );
    }

    [Fact]
    public async Task Items_OtherSpecial_ListsNoneOfTheMarathonTitles()
    {
        using BudgetDatabase database = Database();

        NMDataTable? table = await Edit(database, MediaPermissionKeys.SpecialsManage)
            .Items(Empty.ToString(), null);

        DashboardPages.Ids(table).Should().BeEmpty();
    }

    [Fact]
    public async Task PlaylistForm_SpecialWithThreeTitles_HoldsTheTitlesInPlayOrderAsJson()
    {
        using BudgetDatabase database = Database();

        NMContainer? form = await Edit(database, MediaPermissionKeys.SpecialsManage)
            .PlaylistForm(Marathon.ToString());

        Dictionary<string, string> fields = DashboardSlotReads.FieldValues(form);
        fields["id"].Should().Be(Marathon.ToString());
        List<SpecialItemJson> items = JsonConvert.DeserializeObject<List<SpecialItemJson>>(
            fields["items"]
        )!;
        items
            .Select(item => (item.MediaType, item.MediaId, item.Order))
            .Should()
            .Equal(("episode", Episode, 1), ("movie", 1002, 2), ("movie", NoFileFilm, 3));
    }

    [Fact]
    public async Task PlaylistForm_NoSpecialsManageRight_ReturnsNothing()
    {
        using BudgetDatabase database = Database();

        (await Edit(database).PlaylistForm(Marathon.ToString())).Should().BeNull();
    }

    [Fact]
    public async Task NewSpecialForm_Always_AsksToCreateWithTheCreateAction()
    {
        SpecialsPageController page = new(
            new AdminQueries(new BudgetDatabase(0, 0)),
            Mock.Of<ISpecialWrites>()
        )
        {
            ControllerContext = DashboardPages.As(MediaPermissionKeys.SpecialsManage),
        };

        NMContainer? form = await page.NewSpecialForm();

        DashboardSlotReads
            .Strings(form)
            .Should()
            .Contain(["dashboard.specials.new_special", "/pages/dashboard/specials/create"]);
    }
}
