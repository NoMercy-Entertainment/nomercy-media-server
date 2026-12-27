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
using NoMercy.Database.Queries.Music;
using NoMercy.Pages.Media.Music;
using NoMercy.Rune;
using Xunit;

namespace NoMercy.Tests.Pages.Media;

/// <summary>The music start page: which slots a change refreshes, in today's order.</summary>
[Trait("Category", "Music")]
[Collection(SeededTests.Name)]
public class MusicStartPageTests
{
    private static readonly MethodInfo[] Slots =
    [
        .. typeof(MusicStartPageController)
            .GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly)
            .Where(method => method.GetCustomAttribute<SlotAttribute>() is not null)
            .OrderBy(method => method.MetadataToken),
    ];

    private static string[] SlotsChangedBy(string data) =>
        [
            .. Slots
                .Where(slot =>
                    slot.GetCustomAttributes()
                        .OfType<IUpdateRule>()
                        .Any(rule => rule.Rule.When == "changed" && rule.Rule.Data == data)
                )
                .Select(slot => slot.Name),
        ];

    [Fact]
    public void AMusicLike_RefreshesTheTopItemsTheRecentlyPlayedAndTheFavoriteRows()
    {
        Assert.Equal(
            ["TopItems", "RecentlyPlayed", "FavoriteArtists", "FavoriteAlbums"],
            SlotsChangedBy("MusicLike")
        );
    }

    [Fact]
    public void APlaylistChange_RefreshesThePlaylistRow()
    {
        Assert.Equal(["Playlists"], SlotsChangedBy("Playlist"));
    }

    [Fact]
    public void ALibraryChange_RefreshesTheNewestRows()
    {
        Assert.Equal(["Artists", "Albums", "Genres"], SlotsChangedBy("Library"));
    }

    // The store keeps "/name.jpg"; the server serves music images under /images/music, as every other music answer says.
    [Theory]
    [InlineData(MusicKind.Album)]
    [InlineData(MusicKind.Artist)]
    [InlineData(MusicKind.Playlist)]
    public void ACard_SendsItsCoverAsTheAddressTheServerServes(MusicKind kind)
    {
        MusicCardRow row = new(kind, "made-up-id", "Made-up", "/made-up.jpg", null, null, 3);

        Assert.Equal("/images/music/made-up.jpg", MusicStartPageController.Card(row).Cover);
    }

    // The line names its word by key, with the count, and the singular has its own key: "1 tracks" is wrong in every language.
    [Theory]
    [InlineData(MusicKind.Album, 3, "music.album_tracks")]
    [InlineData(MusicKind.Album, 1, "music.album_tracks_one")]
    [InlineData(MusicKind.Artist, 26, "music.artist_tracks")]
    [InlineData(MusicKind.Artist, 1, "music.artist_tracks_one")]
    [InlineData(MusicKind.Playlist, 0, "music.playlist_tracks")]
    [InlineData(MusicKind.Playlist, 1, "music.playlist_tracks_one")]
    public void ACard_TracksLine_NamesItsWordByKeyAndCount(MusicKind kind, int count, string key)
    {
        MusicCardRow row = new(kind, "made-up-id", "Made-up", null, null, null, count);

        Text line = MusicStartPageController.Card(row).Subtitle!;

        Assert.Equal(key, line.Key);
        Assert.Equal(count, (int)Newtonsoft.Json.Linq.JToken.FromObject(line.Values!)["count"]!);
    }

    [Fact]
    public void ACard_WithoutACover_SendsNone()
    {
        MusicCardRow row = new(MusicKind.Album, "made-up-id", "Made-up", "", null, null, 3);

        Assert.Null(MusicStartPageController.Card(row).Cover);
    }

    [Fact]
    public void ACard_CarriesTheColorsOfItsCover()
    {
        MusicCardRow row = new(
            MusicKind.Album,
            "made-up-id",
            "Made-up",
            "/made-up.jpg",
            """{"cover":{"primary":"rgb(1, 2, 3)"}}""",
            null,
            3
        );

        Assert.Equal(
            "rgb(1, 2, 3)",
            MusicStartPageController.Card(row).ColorPalette?.Cover?.Primary
        );
        Assert.Equal(
            "rgb(1, 2, 3)",
            MusicStartPageController.Top(row, "top", "Made-up")?.ColorPalette?.Cover?.Primary
        );
        Assert.Null(MusicStartPageController.Card(row with { ColorPalette = null }).ColorPalette);
    }

    private static MusicCardRow[] Row(int count) =>
        [
            .. Enumerable
                .Range(1, count)
                .Select(n => new MusicCardRow(
                    MusicKind.Album,
                    $"made-up-{n}",
                    $"Made-up {n}",
                    "",
                    null,
                    null,
                    n
                )),
        ];

    // Today's route shuffles a row with Random.Shuffle from the seed (MusicController.MusicCarousel): the page does the same.
    [Fact]
    public void ARow_WithTheTestSeed_IsShuffledAsTodaysRouteShufflesIt()
    {
        SeededTests.With(7, () =>
        {
            MusicCardRow[] today = Row(12);
            new Random(7).Shuffle(today);

            Assert.Equal(today, MusicStartPageController.Shuffled(Row(12)));
            Assert.NotEqual(Row(12), MusicStartPageController.Shuffled(Row(12)));
        });
    }

    // Today's route sends the "Most listened" cards to web and phone; its TV rows (version=lolomo) hold none.
    [Theory]
    [InlineData(Screen.Phone, true)]
    [InlineData(Screen.Tablet, true)]
    [InlineData(Screen.Desktop, true)]
    [InlineData(Screen.Tv, false)]
    [InlineData(Screen.Cast, false)]
    public void TheTopItems_AreForTheScreensTodaysRouteSendsThemTo(Screen screen, bool shown) =>
        Assert.Equal(
            shown,
            LibrariesPageSlotTests.Fits(typeof(MusicStartPageController), "TopItems", screen)
        );

    [Theory]
    [InlineData(Screen.Phone, false)]
    [InlineData(Screen.Tablet, false)]
    [InlineData(Screen.Desktop, false)]
    [InlineData(Screen.Tv, true)]
    [InlineData(Screen.Cast, true)]
    public void TheRecentlyPlayedRow_IsNotOnTheScreensTodayShowsNone(Screen screen, bool shown) =>
        Assert.Equal(
            shown,
            LibrariesPageSlotTests.Fits(
                typeof(MusicStartPageController),
                "RecentlyPlayed",
                screen
            )
        );

    // Today the web app asks without "version=lolomo" and gets them; the kmp app asks with it and gets none.
    [Theory]
    [InlineData("music_top_items", true)]
    [InlineData("hdr", false)]
    public void TheTopItems_AreForAnAppThatNamesThem(string ability, bool shown) =>
        Assert.Equal(
            shown,
            MusicStartPageController.ShowsTopItems(
                new Device(Screen.Phone, Input.Touch, new HashSet<string> { ability })
            )
        );

    [Fact]
    public void ARow_KeepsEveryCardItGets_AsTodaysRouteDoes()
    {
        Assert.Equal(36, MusicStartPageController.Shuffled(Row(36)).Length);
    }

    [Fact]
    public void ThePage_HasTodaysSevenParts_AndTheRecentlyPlayedRow_InOrder()
    {
        Assert.Equal(
            [
                "TopItems",
                "RecentlyPlayed",
                "FavoriteArtists",
                "FavoriteAlbums",
                "Playlists",
                "Artists",
                "Albums",
                "Genres",
            ],
            Slots.Select(slot => slot.Name)
        );
    }
}
