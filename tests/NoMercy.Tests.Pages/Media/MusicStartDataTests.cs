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

using System.Globalization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.DependencyInjection;
using NoMercy.Database;
using NoMercy.Database.Models.Music;
using NoMercy.Database.Queries.Music;
using NoMercy.Kit.Own;
using NoMercy.Pages.Media;
using NoMercy.Pages.Media.Music;
using NoMercy.Pages.Texts;
using NoMercy.Rune;
using NoMercy.Tests.Database.Queries.Budget;
using Xunit;

namespace NoMercy.Tests.Pages.Media;

/// <summary>Each slot of the music start page answers with the rows of the seeded music, for the caller only.</summary>
[Trait("Category", "Music")]
[Collection(SeededTests.Name)]
public class MusicStartDataTests
{
    private static readonly Ulid MusicFolder = Ulid.Parse("01JZ000000000000000000000A");
    private static readonly Guid Stranger = Guid.NewGuid();

    private static readonly Guid Aria = Guid.NewGuid();
    private static readonly Guid Bo = Guid.NewGuid();
    private static readonly Guid Plain = Guid.NewGuid();
    private static readonly Guid Sunrise = Guid.NewGuid();
    private static readonly Guid Moonlight = Guid.NewGuid();
    private static readonly Guid RoadMix = Guid.NewGuid();
    private static readonly Guid Rock = Guid.NewGuid();
    private static readonly Guid Blues = Guid.NewGuid();
    private static readonly Guid Ghosts = Guid.NewGuid();

    private static readonly BudgetDatabase Database = new(movies: 0, shows: 0, extra: Seed);

    private static readonly BudgetDatabase Empty = new(movies: 0, shows: 0);

    private static void Seed(MediaContext context)
    {
        Track first = AddTrack(context, "First Song", missing: false);
        Track second = AddTrack(context, "Second Song", missing: false);
        Track ghost = AddTrack(context, "Ghost Song", missing: true);

        AddArtist(context, Aria, "Aria North", "/aria.jpg", [first, second]);
        AddArtist(context, Bo, "Bo Vale", "/bo.jpg", [second]);
        AddArtist(context, Plain, "Plain Jane", null, [first]);

        AddAlbum(context, Sunrise, "Sunrise", "/sunrise.jpg", Aria, [first, second]);
        AddAlbum(context, Moonlight, "Moonlight", "/moonlight.jpg", Bo, [second]);

        context.Playlists.Add(
            new()
            {
                Id = RoadMix,
                Name = "Road Mix",
                UserId = BudgetDatabase.Caller,
            }
        );
        context.Playlists.Add(
            new()
            {
                Id = Guid.NewGuid(),
                Name = "Not mine",
                UserId = Stranger,
            }
        );
        context.PlaylistTrack.Add(new(RoadMix, first.Id));

        AddGenre(context, Rock, "rock", [first, second]);
        AddGenre(context, Blues, "blues", [second]);
        AddGenre(context, Ghosts, "ghosts", [ghost]);

        AddPlays(
            context,
            BudgetDatabase.Caller,
            first,
            3,
            new(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc)
        );
        AddPlays(
            context,
            BudgetDatabase.Caller,
            second,
            1,
            new(2026, 2, 1, 0, 0, 0, DateTimeKind.Utc)
        );
        AddPlays(context, Stranger, second, 5, new(2026, 3, 1, 0, 0, 0, DateTimeKind.Utc));

        context.ArtistUser.Add(new(Aria, BudgetDatabase.Caller));
        context.ArtistUser.Add(new(Bo, Stranger));
        context.AlbumUser.Add(new(Moonlight, BudgetDatabase.Caller));
        context.AlbumUser.Add(new(Sunrise, Stranger));
    }

    private static Track AddTrack(MediaContext context, string name, bool missing)
    {
        Track track = new()
        {
            Id = Guid.NewGuid(),
            Name = name,
            TrackNumber = 1,
            DiscNumber = 1,
            Duration = "00:03:00",
            FolderId = MusicFolder,
            MissingSince = missing switch
            {
                true => DateTime.UtcNow.AddDays(-1),
                false => null,
            },
        };
        context.Tracks.Add(track);
        context.LibraryTrack.Add(new(BudgetDatabase.SongsId, track.Id));

        return track;
    }

    private static void AddArtist(
        MediaContext context,
        Guid id,
        string name,
        string? cover,
        Track[] tracks
    )
    {
        context.Artists.Add(
            new()
            {
                Id = id,
                Name = name,
                Cover = cover,
                TitleSort = name.ToLowerInvariant(),
                LibraryId = BudgetDatabase.SongsId,
                FolderId = MusicFolder,
                HostFolder = "/music",
            }
        );
        context.ArtistTrack.AddRange(tracks.Select(track => new ArtistTrack(id, track.Id)));
    }

    private static void AddAlbum(
        MediaContext context,
        Guid id,
        string name,
        string cover,
        Guid artist,
        Track[] tracks
    )
    {
        context.Albums.Add(
            new()
            {
                Id = id,
                Name = name,
                Cover = cover,
                _colorPalette = """{"cover":{"darkVibrant":"#336699","dominant":"#336699"}}""",
                TitleSort = name.ToLowerInvariant(),
                LibraryId = BudgetDatabase.SongsId,
                Library = null!,
                FolderId = MusicFolder,
                LibraryFolder = null!,
                HostFolder = "/music",
            }
        );
        context.AlbumArtist.Add(new(id, artist));
        context.AlbumTrack.AddRange(tracks.Select(track => new AlbumTrack(id, track.Id)));
    }

    private static void AddGenre(MediaContext context, Guid id, string name, Track[] tracks)
    {
        context.MusicGenres.Add(new() { Id = id, Name = name });
        context.AlbumMusicGenre.Add(new(Sunrise, id));
        context.MusicGenreTrack.AddRange(tracks.Select(track => new MusicGenreTrack(id, track.Id)));
    }

    private static void AddPlays(
        MediaContext context,
        Guid user,
        Track track,
        int count,
        DateTime at
    )
    {
        for (int play = 0; play < count; play++)
            context.MusicPlays.Add(new(user, track.Id) { CreatedAt = at });
    }

    private static MusicStartPageController Page(
        BudgetDatabase database,
        HashSet<string>? abilities = null,
        string language = "en"
    )
    {
        ClientInfo client = PageDatabases.Client(Screen.Desktop, language);
        ClientInfo shown = new(
            client.Account,
            new(Screen.Desktop, Input.Pointer, abilities ?? []),
            client.Language,
            client.Country
        );
        ServiceCollection services = new();
        services.AddSingleton(shown);
        services.AddSingleton(new NoMercy.Rune.Engine.PageRenderer(shown));
        services.AddSingleton<IPageTexts, PageTexts>();

        return new(new MusicQueries(database), MusicDetailDatabases.CoversIn(database))
        {
            ControllerContext = new()
            {
                HttpContext = new DefaultHttpContext
                {
                    RequestServices = services.BuildServiceProvider(),
                },
                RouteData = new Microsoft.AspNetCore.Routing.RouteData(),
            },
        };
    }

    private static string[] Titles(NMCarousel? row) =>
        [.. row!.Items.Select(item => Assert.IsType<NMMusicCard>(item.Props).Title!.Key)];

    private static string[] Sorted(IEnumerable<string> names) => [.. names.Order()];

    private static MusicStartPageController PageWithTopItems(BudgetDatabase database) =>
        Page(database, new HashSet<string> { MusicStartPageController.TopItemsAbility });

    [Fact]
    public async Task TopItems_OfAnAppThatAsks_AreTheMostPlayedArtistAlbumAndPlaylistOfTheCaller()
    {
        NMContainer? top = await PageWithTopItems(Database).TopItems();

        NMMusicHomeCard[] cards =
        [
            .. top!.Items.Select(item => Assert.IsType<NMMusicHomeCard>(item.Props)),
        ];
        Assert.Equal(["Aria North", "Sunrise", "Road Mix"], cards.Select(card => card.Title!.Key));
        Assert.Equal(
            [
                "components.cards.most_listened_artist",
                "components.cards.most_listened_album",
                "components.cards.most_listened_playlist",
            ],
            cards.Select(card => card.Label!.Key)
        );
        Assert.Equal(["artist", "album", "playlist"], cards.Select(card => card.Kind));
    }

    [Fact]
    public async Task Rows_OnTheDesktop_NameTheRowBeforeAndAfterThem()
    {
        MusicStartPageController page = Page(Database);

        NMCarousel first = await page.FavoriteArtists();
        NMCarousel second = await page.FavoriteAlbums();
        NMCarousel last = await page.Genres();

        Assert.Equal((null, "favorite-albums"), (first.PreviousId, first.NextId));
        Assert.Equal(("favorite-artists", "playlists"), (second.PreviousId, second.NextId));
        Assert.Equal(("albums", null), (last.PreviousId, last.NextId));
    }

    [Fact]
    public async Task TopItems_OfAnAppThatDoesNotAsk_AreLeftOut() =>
        Assert.Null(await Page(Database).TopItems());

    [Fact]
    public async Task TopItems_OfACallerWhoPlayedNothing_HoldNoCard()
    {
        NMContainer? top = await PageWithTopItems(Empty).TopItems();

        Assert.Empty(top!.Items);
    }

    [Fact]
    public async Task RecentlyPlayed_IsTheAlbumsTheCallerPlayed_NotThoseOfAnotherUser()
    {
        NMCarousel row = await Page(Database).RecentlyPlayed();

        Assert.Equal(["Moonlight", "Sunrise"], Sorted(Titles(row)));
    }

    // The other rows are shuffled by the name of the load; this one says when, so its order is its meaning.
    [Fact]
    public async Task RecentlyPlayed_KeepsTheLatestPlayFirst_WhateverTheNameOfTheLoad()
    {
        List<MusicCardRow> played = await new MusicQueries(Database).RecentlyPlayedAlbums(
            BudgetDatabase.Caller,
            rowSize: 10,
            CancellationToken.None
        );
        string[] latestFirst = [.. played.Select(album => album.Name)];

        foreach (int name in Enumerable.Range(1, 12))
        {
            MusicStartPageController page = Page(Database);
            page.Request.Headers[RowOrder.Header] = name.ToString(CultureInfo.InvariantCulture);

            Assert.Equal(latestFirst, Titles(await page.RecentlyPlayed()));
        }
    }

    [Fact]
    public async Task FavoriteArtists_IsTheArtistsTheCallerLiked_NotThoseOfAnotherUser()
    {
        NMCarousel row = await Page(Database).FavoriteArtists();

        Assert.Equal(["Aria North"], Titles(row));
    }

    [Fact]
    public async Task FavoriteRows_NameTheirTitleByKey()
    {
        MusicStartPageController page = Page(Database);

        Assert.Equal("music.favorite_artists", (await page.FavoriteArtists()).Title?.Key);
        Assert.Equal("music.favorite_albums", (await page.FavoriteAlbums()).Title?.Key);
    }

    // Dutch viewer: the server answers its own words for every key the page sends, the track-count lines in both numbers.
    [Fact]
    public async Task Translations_InDutch_HoldTheFavoriteTitlesAndTheTrackCountLines()
    {
        Translations answer = await Page(Database, language: "nl").Translations();

        Assert.Equal("Favoriete artiesten", answer.Texts["music.favorite_artists"]);
        Assert.Equal("Favoriete albums", answer.Texts["music.favorite_albums"]);
        Assert.Equal("Album • {count} nummers", answer.Texts["music.album_tracks"]);
        Assert.Equal("Album • {count} nummer", answer.Texts["music.album_tracks_one"]);
        Assert.Equal("Artiest • {count} nummers", answer.Texts["music.artist_tracks"]);
        Assert.Equal("Artiest • {count} nummer", answer.Texts["music.artist_tracks_one"]);
        Assert.Equal("Afspeellijst • {count} nummers", answer.Texts["music.playlist_tracks"]);
        Assert.Equal("Afspeellijst • {count} nummer", answer.Texts["music.playlist_tracks_one"]);
    }

    [Fact]
    public async Task FavoriteAlbums_IsTheAlbumsTheCallerLiked_NotThoseOfAnotherUser()
    {
        NMCarousel row = await Page(Database).FavoriteAlbums();

        Assert.Equal(["Moonlight"], Titles(row));
    }

    [Fact]
    public async Task Playlists_IsThePlaylistsOfTheCallerWithALinkToAllOfThem()
    {
        NMCarousel row = await Page(Database).Playlists();

        // A playlist without a cover of its own shows the covers of the albums inside.
        NMGroupCard card = Assert.IsType<NMGroupCard>(Assert.Single(row.Items).Props);
        Assert.Equal("Road Mix", card.Title?.Key);
        Assert.Equal(["/images/music/sunrise.jpg"], CoversOf(card));
        Assert.Equal("/music/playlists", row.MoreLink);
    }

    [Fact]
    public async Task Genres_ShowTheCoversOfTheirAlbums()
    {
        NMCarousel row = await Page(Database).Genres();

        Assert.All(row.Items, item =>
        {
            NMGroupCard card = Assert.IsType<NMGroupCard>(item.Props);
            Assert.Equal(["/images/music/sunrise.jpg"], CoversOf(card));
            Assert.Equal("#336699", card.AccentColor);
        });
    }

    private static string[] CoversOf(NMGroupCard card) =>
        [.. (card.ItemPosters ?? []).Select(poster => poster.Src)];

    [Fact]
    public async Task Artists_IsTheArtistsWithACover_AndNotThoseWithout()
    {
        NMCarousel row = await Page(Database).Artists();

        Assert.Equal(["Aria North", "Bo Vale"], Sorted(Titles(row)));
        Assert.Equal("/music/artists/letter/_", row.MoreLink);
        Assert.All(row.Items, item =>
            Assert.StartsWith("/images/music/", Assert.IsType<NMMusicCard>(item.Props).Cover)
        );
    }

    [Fact]
    public async Task Albums_IsTheAlbumsWithTheirTrackCount()
    {
        NMCarousel row = await Page(Database).Albums();

        Assert.Equal(["Moonlight", "Sunrise"], Sorted(Titles(row)));
        Assert.Equal("/music/albums/letter/_", row.MoreLink);
        Assert.Equal(
            ["music.album_tracks", "music.album_tracks_one"],
            Sorted(
                row.Items.Select(item => Assert.IsType<NMMusicCard>(item.Props).Subtitle!.Key)
                    .Distinct()
            )
        );
    }

    [Fact]
    public async Task Genres_IsTheGenresWithAPlayableTrack_TheBiggestOnes()
    {
        NMCarousel row = await Page(Database).Genres();

        Assert.Equal("library.base.genres", row.Title?.Key);
        NMGroupCard[] cards = [.. row.Items.Select(item => Assert.IsType<NMGroupCard>(item.Props))];
        Assert.Equal(["Blues", "Rock"], Sorted(cards.Select(card => card.Title!.Key)));
        Assert.Equal(
            [("Blues", 1), ("Rock", 2)],
            cards
                .OrderBy(card => card.Title!.Key)
                .Select(card => (card.Title!.Key, card.NumberOfItems))
        );
        Assert.Equal(
            ["library.base.one_item", "library.base.item_count"],
            cards.OrderBy(card => card.Title!.Key).Select(card => card.Subtitle!.Key)
        );
    }

    [Fact]
    public async Task EveryRow_OfAnEmptyLibrary_HoldsNoCard()
    {
        MusicStartPageController page = Page(Empty);

        Assert.Empty((await page.RecentlyPlayed()).Items);
        Assert.Empty((await page.FavoriteArtists()).Items);
        Assert.Empty((await page.FavoriteAlbums()).Items);
        Assert.Empty((await page.Playlists()).Items);
        Assert.Empty((await page.Artists()).Items);
        Assert.Empty((await page.Albums()).Items);
        Assert.Empty((await page.Genres()).Items);
    }
}
