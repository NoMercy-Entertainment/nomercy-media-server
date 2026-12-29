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

using NoMercy.Database.Queries.Music;
using NoMercy.Kit;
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

    private static readonly MusicRepository Today = new(Database, _ => Task.FromResult(false));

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
        PlaylistsPageController page = new(Queries, MusicDetailDatabases.CoversIn(Database))
        {
            ControllerContext = PageDatabases.ContextFor(Screen.Desktop),
        };

        NMGrid? grid = await page.Grid();

        Assert.Equal(2, today.Count);
        Assert.Equal(today, GridPageDatabases.Ids(grid));
    }

    [Fact]
    public async Task ALetterWithNoArtist_DrawsAnEmptyGridAndNoEmptyState()
    {
        NMGrid? grid = await ArtistsPage().Grid("Q");

        Assert.NotNull(grid);
        Assert.Empty(GridPageDatabases.Ids(grid));
        Assert.Null(await ArtistsPage().NothingToShow("Q"));
        Assert.Null(await ArtistsPage().NothingToShow("A"));
    }

    // A letter is lit when, and only when, its page has a card.
    [Fact]
    public async Task ArtistsIndex_LightsTheLettersWhosePageHasACard()
    {
        NMLetterIndex index = await ArtistsPage().Index("_");

        List<LetterEntry> letters = Assert.IsType<List<LetterEntry>>(index.Letters);
        Assert.Equal(("#", 27), (index.Active, letters.Count));
        Assert.Equal("/music/artists/letter/_", letters[0].Link);
        foreach (LetterEntry entry in letters)
            Assert.Equal(
                GridPageDatabases.Ids(await ArtistsPage().Grid(entry.Letter!)).Count > 0,
                entry.Enabled
            );
    }

    [Fact]
    public async Task AlbumsIndex_LightsTheLettersWhosePageHasACard()
    {
        AlbumsLetterPageController Page() =>
            new(Queries) { ControllerContext = PageDatabases.ContextFor(Screen.Phone) };

        NMLetterIndex index = await Page().Index("a");

        List<LetterEntry> letters = Assert.IsType<List<LetterEntry>>(index.Letters);
        Assert.Equal(("A", 27), (index.Active, letters.Count));
        Assert.Equal("/music/albums/letter/B", letters[2].Link);
        foreach (LetterEntry entry in letters)
            Assert.Equal(
                GridPageDatabases.Ids(await Page().Grid(entry.Letter!)).Count > 0,
                entry.Enabled
            );
    }

    private static ArtistsLetterPageController ArtistsPage() =>
        new(Queries) { ControllerContext = PageDatabases.ContextFor(Screen.Desktop) };
}
