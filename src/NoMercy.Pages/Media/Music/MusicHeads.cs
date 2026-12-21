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

using NoMercy.Database.Queries.Music;
using NoMercy.Kit.Own;
using NoMercy.Pages.Media.Cards;

namespace NoMercy.Pages.Media.Music;

/// <summary>
/// The head of a music page: the name, the text and the cover on the kit home card, with the like button
/// an album or an artist has. The kit has no album, artist or playlist head yet (kit type owed).
/// </summary>
public static class MusicHeads
{
    public static NMInfoHead Info(MusicInfoRow info)
    {
        MusicHeadRow row = info.Head;
        string link = LinkOf(row.Kind, row.Id, row.Name);
        NMInfoHead head = new NMInfoHead()
            .WithMediaId(row.Id)
            .WithTitle(row.Name)
            .WithLink(link)
            .WithFavorite(row.Favorite)
            .WithGenres([.. info.Genres.Select(genre => new InfoHeadGenre(genre.Id, genre.Name))])
            .WithTrackCount(info.TrackCount)
            .WithActions(TitleActions.Like(new Uri(link, UriKind.Relative), row.Favorite));

        head = Artists(Facts(head, info), info.Artists);

        return Pictures(head, info);
    }

    // The facts a music head shows only when the library has them.
    private static NMInfoHead Facts(NMInfoHead head, MusicInfoRow info)
    {
        head = HeadOptional.Set(head, info.Country, (own, value) => own.WithCountry(value));
        head = HeadOptional.Set(head, info.Disambiguation, (own, value) =>
            own.WithDisambiguation(value)
        );
        head = HeadOptional.Set(head, info.Head.Description, (own, value) =>
            own.WithOverview(value)
        );

        if (info.TotalSeconds > 0)
            head = head.WithDuration(info.TotalSeconds);

        return info.Year switch
        {
            { } year => head.WithYear(year),
            _ => head,
        };
    }

    private static NMInfoHead Pictures(NMInfoHead head, MusicInfoRow info)
    {
        head = HeadOptional.Set(
            head,
            MusicStartPageController.Served(info.Head.Cover),
            (own, value) => own.WithPoster(value)
        );

        return HeadOptional.Set(
            head,
            MusicStartPageController.Served(info.Backdrop),
            (own, value) => own.WithBackdrop(value)
        );
    }

    // An artist head lists no artists: the head is the artist.
    private static NMInfoHead Artists(NMInfoHead head, IReadOnlyList<MusicRef> artists) =>
        artists.Count switch
        {
            0 => head,
            _ => head.WithArtists([
                .. artists.Select(artist => new InfoHeadArtist(
                    artist.Id,
                    artist.Name,
                    LinkOf(MusicKind.Artist, artist.Id, artist.Name)
                )),
            ]),
        };

    private static string LinkOf(MusicKind kind, string id, string name) =>
        new MusicCardRow(kind, id, name, null, null, null, 0).Link;

    public static NMHomeCard From(MusicHeadRow row)
    {
        string link = LinkOf(row.Kind, row.Id, row.Name);
        NMHomeCard head = new NMHomeCard()
            .WithTitle(row.Name)
            .WithOverview(row.Description ?? string.Empty)
            .WithPoster(MusicStartPageController.Served(row.Cover) ?? string.Empty)
            .WithLink(link);

        return row.Kind switch
        {
            MusicKind.Album or MusicKind.Artist => head.WithActions(
                TitleActions.Like(new Uri(link, UriKind.Relative), row.Favorite)
            ),
            _ => head,
        };
    }
}
