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

using NoMercy.Data.Repositories;
using NoMercy.Database.Queries.Music;
using NoMercy.Kit.Own;
using NoMercy.Pages.Media.Music;
using NoMercy.Rune;
using NoMercy.Tests.Database.Queries.Budget;
using Xunit;

namespace NoMercy.Tests.Pages.Media;

/// <summary>Each music grid page holds the rows, in the order, of the endpoint it sits beside.</summary>
[Trait("Category", "Music")]
public class MusicGridPageTests
{
    private static readonly BudgetDatabase Database = GridPageDatabases.Music;

    private static readonly MusicLetterQueries Queries = new(Database);

    private static readonly MusicRepository Today = new(Database);

    [Theory]
    [InlineData("A")]
    [InlineData("#")]
    [InlineData("Z")]
    public async Task ArtistsLetter_HoldsTheArtistsOfTodaysEndpoint(string letter)
    {
        List<string> today =
        [
            .. (await Today.GetArtistCardsAsync(BudgetDatabase.Caller, letter)).Select(card =>
                card.Id.ToString()
            ),
        ];
        ArtistsLetterPageController page = new(Queries)
        {
            ControllerContext = PageDatabases.ContextFor(Screen.Desktop),
        };

        NMGrid? grid = await page.Grid(letter);

        Assert.NotEmpty(today);
        Assert.Equal(today, GridPageDatabases.Ids(grid));
    }

    [Theory]
    [InlineData("A")]
    [InlineData("#")]
    [InlineData("Z")]
    public async Task AlbumsLetter_HoldsTheAlbumsOfTodaysEndpoint(string letter)
    {
        List<string> today =
        [
            .. (await Today.GetAlbumCardsAsync(BudgetDatabase.Caller, letter, "en")).Select(card =>
                card.Id.ToString()
            ),
        ];
        AlbumsLetterPageController page = new(Queries)
        {
            ControllerContext = PageDatabases.ContextFor(Screen.Desktop),
        };

        NMGrid? grid = await page.Grid(letter);

        Assert.NotEmpty(today);
        Assert.Equal(today, GridPageDatabases.Ids(grid));
    }

    [Fact]
    public async Task Playlists_HoldsTheListsOfTodaysEndpoint()
    {
        List<string> today =
        [
            .. (await Today.GetPlaylistCardsAsync(BudgetDatabase.Caller)).Select(card =>
                card.Id.ToString()
            ),
        ];
        PlaylistsPageController page = new(Queries)
        {
            ControllerContext = PageDatabases.ContextFor(Screen.Desktop),
        };

        NMGrid? grid = await page.Grid();

        Assert.Equal(2, today.Count);
        Assert.Equal(today, GridPageDatabases.Ids(grid));
    }

    [Fact]
    public async Task ALetterWithNoArtist_HasNoGridAndShowsTheEmptyState()
    {
        Assert.Null(await ArtistsPage().Grid("Q"));
        Assert.NotNull(await ArtistsPage().NothingToShow("Q"));
        Assert.Null(await ArtistsPage().NothingToShow("A"));
    }

    private static ArtistsLetterPageController ArtistsPage() =>
        new(Queries) { ControllerContext = PageDatabases.ContextFor(Screen.Desktop) };
}
