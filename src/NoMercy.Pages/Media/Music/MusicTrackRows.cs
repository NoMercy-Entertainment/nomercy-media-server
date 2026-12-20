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
using NoMercy.Database.Queries.Music;
using NoMercy.Kit.Own;
using NoMercy.Pages.Media.Cards;
using NoMercy.Rune;

namespace NoMercy.Pages.Media.Music;

/// <summary>The rows of a track list: one kit track row per track, in the order the query gave.</summary>
public static class MusicTrackRows
{
    /// <summary>One list of tracks, or nothing when there are none.</summary>
    public static NMContainer? List(
        string id,
        MusicTrackList source,
        IReadOnlyList<MusicTrackLine> lines
    ) =>
        lines.Count switch
        {
            0 => null,
            _ => new NMContainer().WithId(id).WithItems(lines.Select(line => Row(line, source))),
        };

    /// <summary>The id of the action that starts the player on a track of a list; the client's music player runs it.</summary>
    public const string PlayId = "music.track.play";

    private const string TypeField = "type";
    private const string ListIdField = "listId";

    // Hours, minutes and seconds as the store keeps them, or minutes and seconds alone.
    private static readonly string[] LengthFormats =
    [
        @"h\:mm\:ss",
        @"h\:mm\:ss\.FFFFFFF",
        @"m\:ss",
        @"m\:ss\.FFFFFFF",
    ];

    /// <summary>One track row. Its play action names the track and the list the page plays it on.</summary>
    public static NMTrackRow Row(MusicTrackLine line, MusicTrackList source)
    {
        Uri link = new($"/music/tracks/{line.Id}", UriKind.Relative);
        NMTrackRow row = new NMTrackRow()
            .WithTrackId(line.Id.ToString())
            .WithNumber(line.Number)
            .WithDisc(line.Disc)
            .WithName(line.Name)
            .WithArtists([
                .. line.Artists.Select(artist => new TrackRowArtist(
                    artist.Id,
                    artist.Name,
                    $"/music/artists/{artist.Id}"
                )),
            ])
            .WithFavorite(line.Favorite)
            .WithLink(link.OriginalString)
            .WithActions(Play(line.Id, source), TitleActions.Like(link, line.Favorite));

        if (Seconds(line.Duration) is { } seconds)
            row = row.WithDuration(seconds);
        if (MusicStartPageController.Served(line.Cover) is { } cover)
            row = row.WithCover(cover);
        if (line.Album is { } album)
            row = row.WithAlbum(
                new TrackRowAlbum(album.Id, album.Name, $"/music/albums/{album.Id}")
            );

        return row;
    }

    // The client starts its music player on the track: StartPlaybackCommand(type, listId, trackId).
    private static UiAction Play(Guid trackId, MusicTrackList source) =>
        new()
        {
            Id = PlayId,
            Action = new()
            {
                Kind = PlayId,
                Target = trackId.ToString(),
                Body = new Dictionary<string, string>
                {
                    [TypeField] = source.Type,
                    [ListIdField] = source.Id.ToString(),
                },
            },
        };

    // The store keeps "00:03:00" or "04:12"; the kit takes seconds. A track without a readable length has none.
    internal static double? Seconds(string duration) =>
        TimeSpan.TryParseExact(
            duration,
            LengthFormats,
            CultureInfo.InvariantCulture,
            out TimeSpan length
        ) switch
        {
            true => length.TotalSeconds,
            false => null,
        };
}
