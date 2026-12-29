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

using Microsoft.AspNetCore.Mvc;
using NoMercy.Api.DTOs.Media;
using NoMercy.Database;
using NoMercy.Database.Queries.Collections;
using NoMercy.Database.Queries.Home;
using NoMercy.Database.Queries.Overview;
using NoMercy.Database.Queries.Specials;
using NoMercy.Kit.Own;
using NoMercy.Pages.Media.Grids;
using NoMercy.Rune;
using NoMercy.Tests.Database.Queries.Budget;
using Xunit;

namespace NoMercy.Tests.Pages.Media;

/// <summary>Each overview grid page holds the cards, in the order, of the endpoint it sits beside.</summary>
[Trait("Category", "Overview")]
public class OverviewGridPageTests
{
    private static readonly BudgetDatabase Database = GridPageDatabases.Titles;

    private static readonly OverviewQueries Overview = new(Database.Viewing());

    [Fact]
    public async Task Collections_HoldsTheCollectionsOfTodaysEndpoint()
    {
        List<string> today =
        [
            .. (
                await new CollectionQueries(Database).GetCollectionsListAsync(
                    BudgetDatabase.Caller,
                    "en",
                    "US",
                    1000,
                    0
                )
            ).Select(collection => collection.Id.ToString()),
        ];
        CollectionsPageController page = new(Overview) { ControllerContext = Context() };

        NMGrid? grid = await page.Grid();

        Assert.Equal(["502", "501"], today);
        Assert.Equal(today, GridPageDatabases.Ids(grid));
    }

    [Fact]
    public async Task Specials_HoldsTheSpecialsOfTodaysEndpoint()
    {
        List<string> today =
        [
            .. (
                await new SpecialCatalogQueries(Database).GetSpecialCardsAsync(
                    BudgetDatabase.Caller,
                    "en",
                    1000,
                    0
                )
            ).Select(special => special.Id.ToString().ToLowerInvariant()),
        ];
        SpecialsPageController page = new(Overview) { ControllerContext = Context() };

        NMGrid? grid = await page.Grid();

        Assert.Equal(3, today.Count);
        Assert.Equal(today, GridPageDatabases.Ids(grid));
    }

    [Theory]
    [InlineData("alpha special", "The Alpha Special", "A")]
    [InlineData(null, "Mid Special", "M")]
    [InlineData("", "Mid Special", "M")]
    [InlineData(null, null, "#")]
    public void TvRow_WithoutASortTitle_IsThatOfTheName(string? sort, string? title, string row)
    {
        Assert.Equal(row, TvRows.LetterOf(sort, title));
    }

    [Fact]
    public async Task Favorites_HoldsTheCardsOfTodaysEndpoint()
    {
        using MediaContext context = Database.CreateDbContext();
        FavoritesData favorites = await new HomeRepository(context, Database).GetFavoritesAsync(
            BudgetDatabase.Caller,
            "en",
            "US"
        );
        List<NmCardDto> cards =
        [
            .. favorites.Movies.Select(movie => new NmCardDto(movie, "US")),
            .. favorites.TvShows.Select(tv => new NmCardDto(tv, "US")),
            .. favorites.Collections.Select(collection => new NmCardDto(collection, "US")),
            .. favorites.Specials.Select(special => new NmCardDto(special, "US")),
        ];
        List<string> today =
        [
            .. cards
                .OrderBy(card => card.Title, StringComparer.OrdinalIgnoreCase)
                .DistinctBy(card => card.Link)
                .Select(card => card.Link.ToString().ToLowerInvariant()),
        ];
        FavoritesPageController page = new(Overview) { ControllerContext = Context() };

        NMGrid? grid = await page.Grid();

        Assert.Equal(3, today.Count);
        Assert.Equal(today, GridPageDatabases.Links(grid).Select(link => link!.ToLowerInvariant()));
    }

    [Fact]
    public async Task EveryCard_CarriesTheSortTitleTheLetterBarJumpsBy()
    {
        CollectionsPageController collections = new(Overview) { ControllerContext = Context() };
        SpecialsPageController specials = new(Overview) { ControllerContext = Context() };

        Assert.Equal(
            ["alpha collection", "bravo collection"],
            SortTitles(await collections.Grid())
        );
        Assert.Equal(
            ["zed special", "alpha special", "mid special"],
            SortTitles(await specials.Grid())
        );
    }

    private static IEnumerable<string?> SortTitles(NMGrid? grid) =>
        grid?.Items.Select(item => item.Props).OfType<NMCard>().Select(card => card.TitleSort)
        ?? [];

    private static ControllerContext Context() => PageDatabases.ContextFor(Screen.Desktop);
}
