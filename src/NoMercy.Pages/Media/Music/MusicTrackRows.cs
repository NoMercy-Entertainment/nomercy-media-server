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
    public static NMContainer? List(string id, IReadOnlyList<MusicTrackLine> lines) =>
        lines.Count switch
        {
            0 => null,
            _ => new NMContainer().WithId(id).WithItems(lines.Select(Row)),
        };

    public static NMTrackRow Row(MusicTrackLine line)
    {
        Uri link = new($"/music/tracks/{line.Id}", UriKind.Relative);
        NMTrackRow row = new NMTrackRow()
            .WithTrackId(line.Id.ToString())
            .WithNumber(line.Number)
            .WithDisc(line.Disc)
            .WithName(line.Name)
            .WithArtists([.. line.Artists.Select(artist => new TrackRowArtist(artist.Id, artist.Name, $"/music/artists/{artist.Id}"))])
            .WithFavorite(line.Favorite)
            .WithLink(link.OriginalString)
            .WithActions(TitleActions.Like(link, line.Favorite));

        if (Seconds(line.Duration) is { } seconds)
            row = row.WithDuration(seconds);
        if (MusicStartPageController.Served(line.Cover) is { } cover)
            row = row.WithCover(cover);
        if (line.Album is { } album)
            row = row.WithAlbum(new TrackRowAlbum(album.Id, album.Name, $"/music/albums/{album.Id}"));

        return row;
    }

    // The store keeps "00:03:00"; the kit takes seconds. A track without a length has none.
    internal static double? Seconds(string duration) =>
        TimeSpan.TryParse(duration, CultureInfo.InvariantCulture, out TimeSpan length) switch
        {
            true => length.TotalSeconds,
            false => null,
        };
}
