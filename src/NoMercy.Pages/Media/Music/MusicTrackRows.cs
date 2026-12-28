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
    /// <remarks>The head row gives the list its colors and says whether the user likes it.</remarks>
    public static NMTrackList? List(
        MusicTrackList source,
        MusicHeadRow? head,
        IReadOnlyList<MusicTrackLine> lines
    ) =>
        lines.Count switch
        {
            0 => null,
            _ => Listed(source, head, lines, isHandheld: false),
        };

    /// <summary>The head and its rows as one part, also when there are no rows: the page of a TV, a phone and a tablet.</summary>
    public static NMTrackList Headed(
        MusicTrackList source,
        MusicHeadRow? row,
        IReadOnlyList<MusicTrackLine> lines,
        NMMusicHead head,
        bool isHandheld
    )
    {
        NMTrackList list = Listed(source, row, lines, isHandheld).WithHead(head);

        return head.Title switch
        {
            null => list,
            { } name => list.WithPageTitle(name),
        };
    }

    private static NMTrackList Listed(
        MusicTrackList source,
        MusicHeadRow? head,
        IReadOnlyList<MusicTrackLine> lines,
        bool isHandheld
    )
    {
        NMTrackList list = new NMTrackList()
            .WithId(ListId)
            .WithShows(source.Shows)
            .WithColumns(source.Columns)
            .WithUnder(source.Under)
            .WithItems(lines.Select(line => Row(line, source, isHandheld)));

        if (lines is [{ } first, ..])
            list = list.WithActions(
                MusicListActions.Of(source, first.Id, head?.Favorite == true, isHandheld)
            );

        return KitPalette.OfStored(head?.ColorPalette) switch
        {
            null => list,
            { } palette => list.WithColorPalette(palette),
        };
    }

    private const string ListId = "tracks";
    private const string DateFormat = "yyyy-MM-dd";

    /// <summary>One track row. Its play action names the track and the list the page plays it on.</summary>
    public static NMTrackRow Row(
        MusicTrackLine line,
        MusicTrackList source,
        bool isHandheld = false
    )
    {
        UiAction like = MusicListActions.Like(
            new($"/music/tracks/{line.Id}", UriKind.Relative),
            line.Favorite,
            isHandheld
        );
        NMTrackRow row = new NMTrackRow()
            .WithShows(Shown.As(MusicSearchCards.TrackKind, line.Id.ToString()))
            .WithTrackId(line.Id.ToString())
            .WithNumber(line.Number)
            .WithDisc(line.Disc)
            .WithName(line.Name)
            .WithArtists([
                .. line.Artists.Select(artist => new TrackRowArtist(
                    artist.Id,
                    artist.Name,
                    MusicTrackList.ArtistPage(artist.Id).OriginalString
                )),
            ])
            .WithFavorite(line.Favorite)
            .WithActions(MusicListActions.Play(MusicListActions.PlayTrack, line.Id, source), like)
            .WithMenu(MusicTrackMenu.Of(line, source, like));

        return WithKnownFacts(row, line);
    }

    // A fact the server does not hold stays off the row.
    private static NMTrackRow WithKnownFacts(NMTrackRow row, MusicTrackLine line)
    {
        if (line.Seconds is { } seconds)
            row = row.WithDuration(seconds);
        if (line.Released is { } released)
            row = row.WithReleaseDate(released.ToString(DateFormat, CultureInfo.InvariantCulture));
        if (MusicStartPageController.Served(line.Cover) is { } cover)
            row = row.WithCover(cover);
        if (line.Album is { } album)
            row = row.WithAlbum(
                new TrackRowAlbum(
                    album.Id,
                    album.Name,
                    MusicTrackList.AlbumPage(album.Id).OriginalString
                )
            );

        return row;
    }
}
