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
using Xunit;

namespace NoMercy.Tests.Pages.Media;

/// <summary>The menu of a track row offers what today's right click offers.</summary>
[Trait("Category", "Music")]
public class MusicTrackMenuTests
{
    private static readonly Guid TrackId = new("00000000-0000-4000-8000-000000000001");
    private static readonly Guid ListId = new("00000000-0000-4000-8000-000000000002");
    private static readonly MusicRef Album = new("album-1", "First Album");
    private static readonly MusicRef Singer = new("artist-1", "First Singer");
    private static readonly MusicRef Guest = new("artist-2", "Second Singer");

    private static UiAction[] MenuOn(MusicTrackList source, params MusicRef[] artists)
    {
        MusicTrackLine line = new(TrackId, "Song", 1, 1, "00:03:00", null, false, artists, Album);
        NMTrackRow row = MusicTrackRows.Row(line, source);

        return [.. row.Menu!];
    }

    private static ActionData ItemOn(MusicTrackList source, string id, params MusicRef[] artists) =>
        MenuOn(source, artists).Single(item => item.Id == id).Action;

    public static TheoryData<MusicTrackList, string> Pages() =>
        new()
        {
            {
                MusicTrackList.Album(ListId),
                "music.track.playlist,like,music.list.queue,artist,share"
            },
            {
                MusicTrackList.Artist(ListId),
                "music.track.playlist,like,music.list.queue,album,share"
            },
            {
                MusicTrackList.Playlist(ListId),
                "remove-from-playlist,music.track.playlist,like,music.list.queue,album,artist,share"
            },
            {
                MusicTrackList.Genre(ListId),
                "music.track.playlist,like,music.list.queue,album,artist,share"
            },
        };

    [Theory]
    [MemberData(nameof(Pages))]
    public void Menu_OnEachPage_LinksNowhereTheUserAlreadyIs(MusicTrackList source, string items)
    {
        Assert.Equal(items, string.Join(",", MenuOn(source, Singer).Select(item => item.Id)));
    }

    [Fact]
    public void Remove_OnAPlaylist_DeletesTheTrackFromThatPlaylist()
    {
        ActionData remove = ItemOn(MusicTrackList.Playlist(ListId), "remove-from-playlist");

        Assert.Equal(
            ("DELETE", $"/music/playlists/{ListId}/tracks/{TrackId}"),
            (remove.Method, remove.Target)
        );
    }

    [Fact]
    public void Queue_OfOneTrack_NamesTheTrackAndItsList()
    {
        ActionData queue = ItemOn(MusicTrackList.Album(ListId), "music.list.queue");

        JObject body = JObject.FromObject(queue.Body!);
        Assert.Equal($"/music/albums/{ListId}", queue.Target);
        Assert.Equal(
            ("album", $"{ListId}", $"{TrackId}"),
            ($"{body["type"]}", $"{body["listId"]}", $"{body["trackId"]}")
        );
    }

    [Fact]
    public void Artist_OfASongByOneSinger_OpensThatSinger()
    {
        ActionData artist = ItemOn(MusicTrackList.Album(ListId), "artist", Singer);

        Assert.Equal(("navigate", "/music/artists/artist-1"), (artist.Kind, artist.Target));
    }

    [Fact]
    public void Artist_OfASongByTwoSingers_ListsBothByName()
    {
        ActionData artist = ItemOn(MusicTrackList.Album(ListId), "artist", Singer, Guest);

        Assert.Equal(
            ["First Singer /music/artists/artist-1", "Second Singer /music/artists/artist-2"],
            artist.Items!.Select(item => $"{item.Title!.Key} {item.Action.Target}")
        );
    }

    [Fact]
    public void Artist_OfASongWithoutASinger_IsLeftOut()
    {
        Assert.DoesNotContain(MenuOn(MusicTrackList.Album(ListId)), item => item.Id == "artist");
    }
}
