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

using Newtonsoft.Json.Linq;
using NoMercy.Database.Queries.Music;
using NoMercy.Kit.Own;
using NoMercy.Pages.Media.Music;
using NoMercy.Rune;
using NoMercy.Tests.Database.Queries.Budget;
using Xunit;

namespace NoMercy.Tests.Pages.Media;

/// <summary>
/// A track row's music.track.play body names the list of the page the row sits on, as the
/// list type and id StartPlaybackCommand takes: { "type": ..., "listId": ... }.
/// </summary>
[Trait("Category", "Music")]
public class MusicTrackPlayBodyTests
{
    private static readonly MusicDetailQueries Queries = new(MusicDetailDatabases.Music);

    private static T Page<T>(T page)
        where T : Microsoft.AspNetCore.Mvc.ControllerBase
    {
        page.ControllerContext = PageDatabases.ContextFor(Screen.Desktop);

        return page;
    }

    // The type and list id of every play action in the container, one pair per row.
    private static List<(string? Type, string? ListId)> PlayBodies(NMTrackList? tracks) =>
        [
            .. tracks!.Items.Select(item =>
            {
                JObject body = JObject.FromObject(
                    ((NMTrackRow)item.Props)
                        .Actions!.Single(action => action.Id == "music.track.play")
                        .Action.Body!
                );

                return (body["type"]?.Value<string>(), body["listId"]?.Value<string>());
            }),
        ];

    private static void AssertEveryRowPlaysOn(NMTrackList? tracks, string type, Guid listId)
    {
        List<(string? Type, string? ListId)> bodies = PlayBodies(tracks);

        Assert.NotEmpty(bodies);
        Assert.All(bodies, body => Assert.Equal((type, listId.ToString()), body));
    }

    [Fact]
    public async Task Album_Rows_PlayTheirOwnTrack()
    {
        NMTrackList? tracks = await Page(new AlbumPageController(Queries))
            .Tracks(MusicDetailDatabases.Sunrise.ToString());

        List<(string? TrackId, string? Target)> plays =
        [
            .. tracks!.Items.Select(item =>
            {
                NMTrackRow row = (NMTrackRow)item.Props;

                return (
                    row.TrackId,
                    row.Actions!.Single(action => action.Id == "music.track.play").Action.Target
                );
            }),
        ];

        Assert.NotEmpty(plays);
        Assert.All(plays, play => Assert.Equal(play.TrackId, play.Target));
        Assert.Equal(plays.Count, plays.Select(play => play.Target).Distinct().Count());
    }

    [Fact]
    public async Task Album_Rows_PlayOnTheAlbum()
    {
        NMTrackList? tracks = await Page(new AlbumPageController(Queries))
            .Tracks(MusicDetailDatabases.Sunrise.ToString());

        AssertEveryRowPlaysOn(tracks, "album", MusicDetailDatabases.Sunrise);
    }

    [Fact]
    public async Task Artist_Rows_PlayOnTheArtist()
    {
        NMTrackList? tracks = await Page(new ArtistPageController(Queries))
            .Tracks(MusicDetailDatabases.MainArtist.ToString());

        AssertEveryRowPlaysOn(tracks, "artist", MusicDetailDatabases.MainArtist);
    }

    [Fact]
    public async Task Playlist_Rows_PlayOnThePlaylist()
    {
        NMTrackList? tracks = await Page(new PlaylistPageController(Queries))
            .Tracks(MusicDetailDatabases.RoadMix.ToString());

        AssertEveryRowPlaysOn(tracks, "playlist", MusicDetailDatabases.RoadMix);
    }

    [Fact]
    public async Task Genre_Rows_PlayOnTheGenre()
    {
        NMTrackList? tracks = await Page(new GenrePageController(Queries))
            .Tracks(MusicDetailDatabases.Rock.ToString());

        AssertEveryRowPlaysOn(tracks, "genre", MusicDetailDatabases.Rock);
    }

    [Fact]
    public async Task LikedTracks_Rows_PlayOnTheFavouritesOfTheCaller()
    {
        NMTrackList? tracks = await Page(new LikedTracksPageController(Queries)).Tracks();

        AssertEveryRowPlaysOn(tracks, "favorites", BudgetDatabase.Caller);
    }
}
