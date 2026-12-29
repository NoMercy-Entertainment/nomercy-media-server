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

using NoMercy.Authorization;
using NoMercy.Database.Queries.Music;
using NoMercy.Kit.Own;
using NoMercy.Pages.Media.Music;
using NoMercy.Rune;
using Xunit;

namespace NoMercy.Tests.Pages.Media;

/// <summary>The head of each music page: today's kind, name, artists, year and totals.</summary>
[Trait("Category", "Music")]
public class MusicHeadTests
{
    private const string Palette = """{"cover":{"primary":"rgb(1, 2, 3)"}}""";

    private static readonly MusicDetailQueries Queries = new(MusicDetailDatabases.Music);

    private static T Page<T>(T page)
        where T : Microsoft.AspNetCore.Mvc.ControllerBase
    {
        page.ControllerContext = PageDatabases.ContextFor(Screen.Desktop);

        return page;
    }

    private static MusicHeadRow Row(string? palette) =>
        new(
            MusicKind.Album,
            Guid.Empty.ToString(),
            "Sunrise",
            Cover: null,
            Description: null,
            Favorite: true,
            palette,
            Year: null
        );

    [Fact]
    public async Task AlbumHead_HoldsTheKindTheNameTheYearAndTheArtistWithAPage()
    {
        NMMusicHead? head = await Page(new AlbumPageController(Queries))
            .Head(MusicDetailDatabases.Sunrise.ToString());

        Assert.Equal(
            ("common.album", "Sunrise", 2001, $"/music/albums/{MusicDetailDatabases.Sunrise}"),
            (head?.Kind?.Key, head?.Title?.Key, head?.Year, head?.Link)
        );
        MusicHeadArtist artist = Assert.Single(head?.Artists ?? []);
        Assert.Equal(
            ("Aria North", $"/music/artists/{MusicDetailDatabases.MainArtist}"),
            (artist.Name, artist.Link?.ToLowerInvariant())
        );
    }

    [Fact]
    public async Task ArtistHead_NamesNoArtists()
    {
        NMMusicHead? head = await Page(new ArtistPageController(Queries))
            .Head(MusicDetailDatabases.MainArtist.ToString());

        Assert.Equal(("common.artist", "Aria North"), (head?.Kind?.Key, head?.Title?.Key));
        Assert.Null(head?.Artists);
    }

    [Fact]
    public async Task PlaylistAndGenreHeads_HoldTheirKindAndName()
    {
        NMMusicHead? playlist = await Page(new PlaylistPageController(Queries))
            .Head(MusicDetailDatabases.RoadMix.ToString());
        NMMusicHead? genre = await Page(new GenrePageController(Queries))
            .Head(MusicDetailDatabases.Rock.ToString());

        Assert.Equal(
            ("common.playlist", "Road Mix", 3),
            (playlist?.Kind?.Key, playlist?.Title?.Key, playlist?.TrackCount)
        );
        Assert.Equal(("common.genre", "Rock"), (genre?.Kind?.Key, genre?.Title?.Key));
    }

    [Fact]
    public async Task LikedHead_CountsTheLikedTracksAndHasNoCover()
    {
        NMMusicHead head = await Page(new LikedTracksPageController(Queries)).Head();

        Assert.Equal(
            ("common.track", "music.favorite_tracks", 1, 130d, null),
            (head.Kind?.Key, head.Title?.Key, head.TrackCount, head.Duration, head.Cover)
        );
    }

    [Theory]
    [InlineData(Screen.Desktop, MediaPermissionKeys.MusicManage, 1)]
    [InlineData(Screen.Desktop, MediaPermissionKeys.LibraryManage, 0)]
    [InlineData(Screen.Phone, MediaPermissionKeys.MusicManage, 0)]
    public async Task AlbumHead_LetsOnlyAMusicManagerOnADesktopChangeTheCover(
        Screen screen,
        string right,
        int presses
    )
    {
        AlbumPageController page = new(Queries)
        {
            ControllerContext = PageDatabases.ContextFor(screen, rights: right),
        };

        NMMusicHead? head = await page.Head(MusicDetailDatabases.Sunrise.ToString());

        Assert.NotNull(head);
        Assert.Equal(presses, head.Actions?.Count(one => one?.Id == "edit-cover") ?? 0);
    }

    [Fact]
    public void Edit_OpensTheWindowWithWhatTheAlbumHasNow()
    {
        MusicTrackList list = MusicTrackList.Album(Guid.Empty);

        UiAction edit = MusicListActions.Edit(
            Row(palette: null) with
            {
                Description = "Text",
            },
            list
        );

        Assert.Equal(
            ("music.record.edit", list.Link.OriginalString, "music.change_cover"),
            (edit.Action?.Kind, edit.Action?.Target, edit.Title?.Key)
        );
        Assert.Equal(
            new Dictionary<string, string>
            {
                ["type"] = "album",
                ["listId"] = Guid.Empty.ToString(),
                ["name"] = "Sunrise",
                ["description"] = "Text",
                ["cover"] = string.Empty,
            },
            edit.Action?.Body
        );
    }

    [Fact]
    public async Task AlbumHead_OfAnAlbumTheCallerMayNotSee_IsNothing()
    {
        NMMusicHead? head = await Page(new AlbumPageController(Queries))
            .Head(Guid.NewGuid().ToString());

        Assert.Null(head);
    }

    [Fact]
    public void HeadAndTrackList_TakeTheColorsOfTheStoredCover()
    {
        MusicTrackLine line = new(Guid.NewGuid(), "Song", 1, 1, "00:03:00", null, false, [], null);
        MusicTrackList list = MusicTrackList.Album(Guid.Empty);

        NMMusicHead head = MusicHeads.Of(Row(Palette), list, [line]);
        NMTrackList? tracks = MusicTrackRows.List(list, Row(Palette), [line]);

        Assert.Equal(
            ("rgb(1, 2, 3)", "rgb(1, 2, 3)"),
            (head.ColorPalette?.Cover?.Primary, tracks?.ColorPalette?.Cover?.Primary)
        );
        Assert.Null(MusicHeads.Of(Row(palette: null), list, [line]).ColorPalette);
    }

    [Theory]
    [InlineData(null, 2003)]
    [InlineData(1999, 1999)]
    public void Head_WithoutAYearOfItsOwn_TakesTheYearOfItsFirstTrack(int? own, int shown)
    {
        MusicTrackLine line = new(Guid.NewGuid(), "Song", 1, 1, "00:03:00", null, false, [], null)
        {
            AlbumYear = 2003,
            Released = new DateTime(2019, 3, 24, 0, 0, 0, DateTimeKind.Utc),
        };

        NMMusicHead head = MusicHeads.Of(
            Row(palette: null) with
            {
                Year = own,
            },
            MusicTrackList.Artist(Guid.Empty),
            [line]
        );

        Assert.Equal(shown, head.Year);
    }

    [Theory]
    [InlineData(typeof(AlbumPageController))]
    [InlineData(typeof(PlaylistPageController))]
    [InlineData(typeof(GenrePageController))]
    public void MusicPage_DrawsItsHeadThenItsTracksAboveItsOtherRows(Type page)
    {
        Assert.Equal(["Head", "Tracks", "NothingToShow"], SlotsOf(page, Screen.Desktop).Take(3));
        Assert.Equal(["HeadedTracks", "NothingToShow"], SlotsOf(page, Screen.Tv).Take(2));
        Assert.Equal(["HeadedTracks", "NothingToShow"], SlotsOf(page, Screen.Phone).Take(2));
    }

    [Theory]
    [InlineData(Screen.Desktop, new[] { "Banner", "Panels", "NothingToShow" })]
    [InlineData(Screen.Phone, new[] { "HeadedTracks", "NothingToShow" })]
    [InlineData(Screen.Tv, new[] { "HeadedTracks", "NothingToShow" })]
    public void ArtistPage_DrawsTheHeadAndTracksOfItsScreenFirst(Screen screen, string[] slots)
    {
        Assert.Equal(slots, SlotsOf(typeof(ArtistPageController), screen).Take(slots.Length));
    }

    [Theory]
    [InlineData(Screen.Phone)]
    [InlineData(Screen.Tablet)]
    public void ArtistPage_OnAHandheld_HasNoCardRows(Screen screen)
    {
        string[] rows = ["Albums", "Featured", "LikedAlbums"];

        Assert.Empty(SlotsOf(typeof(ArtistPageController), screen).Intersect(rows));
        Assert.Equal(3, SlotsOf(typeof(ArtistPageController), Screen.Tv).Intersect(rows).Count());
    }

    [Theory]
    [InlineData(Screen.Phone)]
    [InlineData(Screen.Tablet)]
    public void GenresPage_OnAHandheld_HasTheLetterBar(Screen screen)
    {
        Assert.Contains("Index", SlotsOf(typeof(GenresPageController), screen));
        Assert.DoesNotContain("Index", SlotsOf(typeof(GenresPageController), Screen.Desktop));
    }

    [Theory]
    [InlineData(Screen.Phone, "music.list.play like", "components.buttons.unfavorite")]
    [InlineData(Screen.Tv, "music.list.play back like", "components.buttons.unfavorite")]
    [InlineData(Screen.Desktop, "music.list.play share like", "components.buttons.favorite")]
    public void ListButtons_AreThoseOfTodaysScreen(Screen screen, string ids, string heart)
    {
        UiAction[] buttons =
        [
            .. MusicListActions
                .Of(MusicTrackList.Album(Guid.Empty), Guid.NewGuid(), true, screen)
                .OfType<UiAction>(),
        ];

        Assert.Equal(ids, string.Join(' ', buttons.Select(button => button.Id)));
        Assert.Equal(heart, buttons.Single(button => button.Id == "like").Title?.Key);
    }

    private static IEnumerable<string> SlotsOf(Type page, Screen screen) =>
        page.GetMethods()
            .Where(method => SlotOf(method) is not null && IsShownOn(method, screen))
            .OrderBy(method => SlotOf(method)?.Order)
            .Select(method => method.Name);

    private static bool IsShownOn(System.Reflection.MethodInfo method, Screen screen) =>
        method
            .GetCustomAttributes(typeof(ShowForAttribute), inherit: true)
            .OfType<ShowForAttribute>()
            .All(label => label.Screens.Count == 0 || label.Screens.Contains(screen));

    private static SlotAttribute? SlotOf(System.Reflection.MethodInfo method) =>
        method
            .GetCustomAttributes(typeof(SlotAttribute), inherit: true)
            .OfType<SlotAttribute>()
            .SingleOrDefault();
}
