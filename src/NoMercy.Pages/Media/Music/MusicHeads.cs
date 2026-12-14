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
    // The artists, the track count, the country and the disambiguation have no info head field yet (kit type owed).
    public static NMInfoHead Info(MusicInfoRow info)
    {
        MusicHeadRow row = info.Head;
        string link = new MusicCardRow(row.Kind, row.Id, row.Name, null, null, null, 0).Link;
        NMInfoHead head = new NMInfoHead()
            .WithMediaId(row.Id)
            .WithTitle(row.Name)
            .WithLink(link)
            .WithFavorite(row.Favorite)
            .WithGenres([.. info.Genres.Select(genre => new InfoHeadGenre(genre.Id, genre.Name))])
            .WithActions(TitleActions.Like(new Uri(link, UriKind.Relative), row.Favorite));

        head = HeadOptional.Set(head, row.Description, (own, value) => own.WithOverview(value));
        head = HeadOptional.Set(head, MusicStartPageController.Served(row.Cover), (own, value) =>
            own.WithPoster(value)
        );
        head = HeadOptional.Set(
            head,
            MusicStartPageController.Served(info.Backdrop),
            (own, value) => own.WithBackdrop(value)
        );

        return info.Year switch
        {
            { } year => head.WithYear(year),
            _ => head,
        };
    }

    public static NMHomeCard Of(MusicHeadRow row)
    {
        string link = new MusicCardRow(row.Kind, row.Id, row.Name, null, null, null, 0).Link;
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
