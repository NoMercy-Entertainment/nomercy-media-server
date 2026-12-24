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
using NoMercy.Kit.Own;
using NoMercy.Pages.Media.Cards;
using NoMercy.Pages.Media.Music;
using NoMercy.Rune;
using NoMercy.Tests.Database.Queries.Budget;
using Xunit;

namespace NoMercy.Tests.Pages.Media;

/// <summary>The music letter, playlist and genre pages: their empty state, and the head of one genre.</summary>
[Trait("Category", "Music")]
public class MusicPagesDataTests
{
    private static readonly BudgetDatabase Letters = GridPageDatabases.Music;

    private static readonly BudgetDatabase Detail = MusicDetailDatabases.Music;

    private static readonly BudgetDatabase Nothing = new(movies: 0, shows: 0);

    private static T Page<T>(T page)
        where T : Microsoft.AspNetCore.Mvc.ControllerBase
    {
        page.ControllerContext = PageDatabases.ContextFor(Screen.Desktop);

        return page;
    }

    private static void AssertIsTheEmptyState(NMEmptyState? state)
    {
        Assert.Equal("library.base.nothing_yet", state?.Title?.Key);
        Assert.Equal("library.base.nothing_yet_message", state?.Message?.Key);
        Assert.Equal("library", state?.Icon);
    }

    [Fact]
    public async Task ArtistsLetterPageController_NothingToShow_IsTheEmptyStateOnlyForALetterWithoutArtists()
    {
        ArtistsLetterPageController PageOf() => Page(new ArtistsLetterPageController(new(Letters)));

        Assert.Null(await PageOf().NothingToShow("A"));
        AssertIsTheEmptyState(await PageOf().NothingToShow("Q"));
    }

    [Fact]
    public async Task AlbumsLetterPageController_NothingToShow_IsTheEmptyStateOnlyForALetterWithoutAlbums()
    {
        AlbumsLetterPageController PageOf() => Page(new AlbumsLetterPageController(new(Letters)));

        Assert.Null(await PageOf().NothingToShow("A"));
        AssertIsTheEmptyState(await PageOf().NothingToShow("Q"));
    }

    [Fact]
    public async Task PlaylistsPageController_NothingToShow_IsTheEmptyStateOnlyWithoutPlaylists()
    {
        PlaylistsPageController seeded = Page(new PlaylistsPageController(new(Letters)));
        PlaylistsPageController bare = Page(new PlaylistsPageController(new(Nothing)));

        Assert.Null(await seeded.NothingToShow());
        AssertIsTheEmptyState(await bare.NothingToShow());
    }

    [Fact]
    public async Task GenresLetterPageController_NothingToShow_IsTheEmptyStateOnlyForALetterWithoutGenres()
    {
        GenresLetterPageController PageOf() => Page(new GenresLetterPageController(new(Detail)));

        Assert.Null(await PageOf().NothingToShow("r"));
        AssertIsTheEmptyState(await PageOf().NothingToShow("q"));
    }

    [Fact]
    public async Task GenrePageController_Head_IsTheMusicHeadOfTheGenreAndNothingForAnUnknownOne()
    {
        GenrePageController page = Page(new GenrePageController(new(Detail)));

        NMMusicHead? head = await page.Head(MusicDetailDatabases.Rock.ToString());

        Assert.Equal("rock", head?.Title?.Key);
        Assert.Null(await page.Head(Guid.NewGuid().ToString()));
        Assert.Null(await page.Head("not-a-guid"));
    }
}
