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

using Microsoft.EntityFrameworkCore;
using NoMercy.Api.DTOs.Music;
using NoMercy.Database;
using NoMercy.Database.Models.Music;
using NoMercy.Database.Queries.Music;
using NoMercy.Kit.Own;
using NoMercy.Pages.Media.Music;
using NoMercy.Rune;
using NoMercy.Tests.Database.Queries.Budget;
using Xunit;

namespace NoMercy.Tests.Pages.Media;

/// <summary>The album and artist pages open with the kit info head, holding what today's answers hold.</summary>
[Trait("Category", "Music")]
public class MusicInfoHeadTests
{
    private static readonly BudgetDatabase Database = MusicDetailDatabases.Music;

    private static readonly MusicDetailQueries Queries = new(Database);

    private static T Page<T>(T page)
        where T : Microsoft.AspNetCore.Mvc.ControllerBase
    {
        page.ControllerContext = PageDatabases.ContextFor(Screen.Desktop);

        return page;
    }

    [Fact]
    public async Task AlbumHead_HoldsTheFactsOfTodaysAlbumAnswer()
    {
        using MediaContext context = Database.CreateDbContext();
        Album album = await context
            .Albums.Include(row => row.Images)
            .Include(row => row.Translations)
            .Include(row => row.AlbumTrack)
                .ThenInclude(link => link.Track)
            .SingleAsync(row => row.Id == MusicDetailDatabases.Sunrise);
        AlbumsResponseItemDto today = new(album);

        NMInfoHead? head = await Page(new AlbumPageController(Queries))
            .Head(MusicDetailDatabases.Sunrise.ToString());

        Assert.Equal(
            (
                today.Name,
                today.Link.ToString().ToLowerInvariant(),
                today.Cover,
                today.Backdrop,
                2001,
                "rock"
            ),
            (
                head?.Title,
                head?.Link?.ToLowerInvariant(),
                head?.Poster,
                head?.Backdrop,
                head?.Year,
                string.Join(",", head?.Genres?.Select(genre => genre.Name) ?? [])
            )
        );
    }

    [Fact]
    public async Task ArtistHead_HoldsTheBackdropOfTodaysArtistAnswer()
    {
        NMInfoHead? head = await Page(new ArtistPageController(Queries))
            .Head(MusicDetailDatabases.MainArtist.ToString());

        Assert.Equal(
            (
                "Aria North",
                $"/music/artists/{MusicDetailDatabases.MainArtist}".ToLowerInvariant(),
                "/images/music/aria-wall.jpg",
                true
            ),
            (head?.Title, head?.Link?.ToLowerInvariant(), head?.Backdrop, head?.Favorite)
        );
    }

    [Fact]
    public async Task AlbumHead_OfAnAlbumTheCallerMayNotSee_IsNothing()
    {
        NMInfoHead? head = await Page(new AlbumPageController(Queries))
            .Head(Guid.NewGuid().ToString());

        Assert.Null(head);
    }
}
