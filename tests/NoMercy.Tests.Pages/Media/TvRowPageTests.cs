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
using NoMercy.Database.Queries.Anime;
using NoMercy.Database.Queries.Overview;
using NoMercy.Database.Queries.Titles;
using NoMercy.Kit.Own;
using NoMercy.Pages.Media.Cards;
using NoMercy.Pages.Media.Grids;
using NoMercy.Rune;
using NoMercy.Tests.Database.Queries.Budget;
using Xunit;

namespace NoMercy.Tests.Pages.Media;

/// <summary>A list page on a TV: a hero on its first card and the rows today's version=lolomo sends.</summary>
[Trait("Category", "Catalog")]
public class TvRowPageTests
{
    private static readonly BudgetDatabase Catalog = GridPageCatalog.Catalog;

    private static readonly TitleListQueries Lists = new(Catalog.Viewing());

    private static readonly AnimeGroupQueries Groups = new(Catalog.Viewing());

    private static readonly OverviewQueries Overview = new(GridPageDatabases.Titles.Viewing());

    private static TPage OnATv<TPage>(TPage page)
        where TPage : ControllerBase
    {
        page.ControllerContext = PageDatabases.ContextFor(Screen.Tv);

        return page;
    }

    [Fact]
    public async Task Genre_HasOneRowPerLetter_UnderAHeroOnItsFirstTitle()
    {
        GenrePageController page = OnATv(new GenrePageController(Lists));

        List<string> rows = GridPageDatabases.Rows(await page.TitleRows("28"));

        Assert.Equal(["A: 301", "S: 2001"], rows);
        Assert.Equal("Alpha Film", (await page.Hero("28"))?.Title);
    }

    [Fact]
    public async Task Collections_HaveOneRowPerLetter()
    {
        CollectionsPageController page = OnATv(new CollectionsPageController(Overview));

        Assert.Equal(["A: 502", "B: 501"], GridPageDatabases.Rows(await page.CardRows()));
        Assert.Equal("Alpha", (await page.Hero())?.Title);
    }

    [Fact]
    public async Task AnimeThemes_HaveOneRowPerLetter()
    {
        AnimeThemesPageController page = OnATv(new AnimeThemesPageController(Groups));

        Assert.Equal(["I: 2", "M: 1"], GridPageDatabases.Rows(await page.CardRows()));
        Assert.Equal("Isekai", (await page.Hero())?.Title);
    }

    [Fact]
    public async Task AnimeSeasons_HaveOneRowPerYear_NewestFirst()
    {
        AnimeSeasonsPageController page = OnATv(new AnimeSeasonsPageController(Groups));

        Assert.Equal(["2022: 3 2", "2021: 1"], GridPageDatabases.Rows(await page.CardRows()));
    }

    [Fact]
    public async Task OneAnimeTheme_IsOneRowUnderItsName()
    {
        AnimeThemePageController page = OnATv(new AnimeThemePageController(Lists, Groups));

        Assert.Equal(["Mecha: 301 2001"], GridPageDatabases.Rows(await page.TitleRows("1")));
        Assert.Equal("Alpha Film", (await page.Hero("1"))?.Title);
    }

    [Fact]
    public async Task OneAnimeSeason_IsOneRowNamedByItsQuarterAndYear()
    {
        AnimeSeasonPageController page = OnATv(new AnimeSeasonPageController(Lists, Groups));

        NMCarousel row = Assert.Single(await page.TitleRows("1"));

        Assert.Equal(new Text(KitCards.Winter, new { year = 2021 }).ToString(), $"{row.Title}");
    }
}
