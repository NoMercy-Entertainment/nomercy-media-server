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
using NoMercy.Database.Queries.Music;
using NoMercy.Kit.Own;
using NoMercy.Pages.Media.Grids;
using NoMercy.Pages.Media.Music;
using NoMercy.Rune;
using NoMercy.Tests.Database.Queries.Budget;
using Xunit;
using GenresPageController = NoMercy.Pages.Media.Music.GenresPageController;

namespace NoMercy.Tests.Pages.Media;

/// <summary>A music list on a TV: a hero on its first card and the rows today's version=lolomo sends.</summary>
[Trait("Category", "Music")]
public class MusicTvRowPageTests
{
    private static readonly MusicLetterQueries Letters = new(GridPageDatabases.Music);

    private static readonly BudgetDatabase Detail = MusicDetailDatabases.Music;

    private static TPage OnATv<TPage>(TPage page)
        where TPage : ControllerBase
    {
        page.ControllerContext = PageDatabases.ContextFor(Screen.Tv);

        return page;
    }

    private static string[] TitlesOf(IEnumerable<NMCarousel> rows) =>
        [.. rows.Select(row => $"{row.Title?.Key} {row.Title?.Values}")];

    private static string TitleOf(string key, string letter) => $"{key} {new { letter }}";

    [Theory]
    [InlineData("_")]
    [InlineData("all")]
    public async Task EveryArtist_StandsInTheRowOfItsLetter_WithTheOtherNamesLast(string letter)
    {
        ArtistsLetterPageController page = OnATv(new ArtistsLetterPageController(Letters));

        List<NMCarousel> rows = [.. await page.LetterRows(letter)];

        Assert.Equal(
            [
                TitleOf("music.artists_under", "A"),
                TitleOf("music.artists_under", "Z"),
                TitleOf("music.artists_under", "#"),
            ],
            TitlesOf(rows)
        );
        Assert.Equal("Aaron", (await page.Hero(letter))?.Title);
    }

    [Fact]
    public async Task OneLetter_IsOneRow()
    {
        AlbumsLetterPageController page = OnATv(new AlbumsLetterPageController(Letters));

        NMCarousel row = Assert.Single(await page.LetterRows("z"));

        Assert.Equal([TitleOf("music.albums_under", "Z")], TitlesOf([row]));
        Assert.Single(row.Items);
    }

    [Fact]
    public async Task ALetterWithoutArtists_SaysSoInOneLine()
    {
        ArtistsLetterPageController page = OnATv(new ArtistsLetterPageController(Letters));

        NMEmptyState? empty = await page.NothingToShow("q");

        Assert.Empty(await page.LetterRows("q"));
        Assert.Equal(OffsetGridPage.NoContentTitle, empty?.Title?.Key);
        Assert.Null(empty?.Message);
    }

    [Fact]
    public async Task Genres_HaveOneRowPerLetter()
    {
        GenresPageController page = OnATv(
            new GenresPageController(new(Detail), MusicDetailDatabases.CoversIn(Detail))
        );

        Assert.Equal(
            [TitleOf("music.genres_under", "B"), TitleOf("music.genres_under", "R")],
            TitlesOf(await page.LetterRows())
        );
        Assert.Equal("Blues", (await page.Hero())?.Title);
        Assert.All((await page.LetterRows()).SelectMany(row => row.Items), card =>
            Assert.Null(Assert.IsType<NMGroupCard>(card.Props).Subtitle)
        );
    }
}
