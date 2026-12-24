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

using System.Reflection;
using Microsoft.AspNetCore.Authorization;
using NoMercy.Authorization;
using NoMercy.Database.Queries.Music;
using NoMercy.Kit.Own;
using NoMercy.Pages.Media;
using NoMercy.Pages.Media.Cards;
using NoMercy.Pages.Media.Music;
using NoMercy.Rune;
using Xunit;
using OffsetGridPage = NoMercy.Pages.Media.Grids.OffsetGridPage;

namespace NoMercy.Tests.Pages.Media;

/// <summary>The data the music detail pages carry: access, totals, the genre cover and the empty state.</summary>
[Trait("Category", "Music")]
public class MusicDetailDataTests
{
    private static readonly MusicDetailQueries Queries = new(MusicDetailDatabases.Music);

    private static T Page<T>(T page)
        where T : Microsoft.AspNetCore.Mvc.ControllerBase
    {
        page.ControllerContext = PageDatabases.ContextFor(Screen.Desktop);

        return page;
    }

    public static TheoryData<string> MusicPages()
    {
        TheoryData<string> names = [];
        foreach (
            Type page in typeof(MusicStartPageController)
                .Assembly.GetTypes()
                .Where(type => type.Namespace == typeof(MusicStartPageController).Namespace)
                .Where(type => !type.IsAbstract && type.IsAssignableTo(typeof(MediaPage)))
        )
            names.Add(page.FullName!);

        return names;
    }

    [Theory]
    [MemberData(nameof(MusicPages))]
    public void MusicPage_RequiresTheMusicReadPolicy(string pageName)
    {
        Type page = typeof(MusicStartPageController).Assembly.GetType(pageName)!;

        List<string?> policies =
        [
            .. page.GetCustomAttributes<AuthorizeAttribute>(inherit: true)
                .Select(attribute => attribute.Policy),
        ];

        policies.Should().Contain(MediaPermissionKeys.MusicRead);
    }

    [Fact]
    public async Task AlbumHead_CarriesTheTrackCountAndTheTotalSeconds()
    {
        NMMusicHead? head = await Page(new AlbumPageController(Queries))
            .Head(MusicDetailDatabases.Sunrise.ToString());

        (head!.TrackCount, head.Duration).Should().Be((3, 580d));
    }

    [Fact]
    public async Task ArtistHead_CarriesTheTotalSeconds()
    {
        NMMusicHead? head = await Page(new ArtistPageController(Queries))
            .Head(MusicDetailDatabases.OtherArtist.ToString());

        (head!.TrackCount, head.Duration).Should().Be((2, 210d));
    }

    [Fact]
    public async Task GenreHead_ShowsTheCoverOfItsAlbums()
    {
        NMMusicHead? head = await Page(new GenrePageController(Queries))
            .Head(MusicDetailDatabases.Rock.ToString());

        head!.Cover.Should().Be("/images/music/cover.jpg");
    }

    [Fact]
    public async Task Tracks_OfAnEmptyList_ShowTheEmptyState()
    {
        NMEmptyState? empty = await Page(new GenrePageController(Queries))
            .NothingToShow(Guid.NewGuid().ToString());

        (string? Title, string? Icon) shown = (empty?.Title?.Key, empty?.Icon);
        shown.Should().Be((OffsetGridPage.NothingTitle, "library"));
    }

    [Fact]
    public async Task Tracks_OfAFilledList_ShowNoEmptyState()
    {
        NMEmptyState? empty = await Page(new GenrePageController(Queries))
            .NothingToShow(MusicDetailDatabases.Rock.ToString());

        empty.Should().BeNull();
    }

    [Fact]
    public async Task LikedTracks_OfAUserWithoutLikes_ShowTheEmptyState()
    {
        LikedTracksPageController page = new(Queries)
        {
            ControllerContext = PageDatabases.ContextFor(Screen.Desktop, user: Guid.NewGuid()),
        };

        NMEmptyState? empty = await page.NothingToShow();

        (empty?.Title?.Key).Should().Be(OffsetGridPage.NothingTitle);
    }
}
