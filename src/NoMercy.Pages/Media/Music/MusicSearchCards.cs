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
using NoMercy.Rune;

namespace NoMercy.Pages.Media.Music;

/// <summary>The music results of a search as kit rows: one carousel per kind, nothing when empty.</summary>
public static class MusicSearchCards
{
    public const string TrackKind = "track";

    public static NMCarousel? Row<T>(
        string id,
        Text title,
        List<T> found,
        Func<T, IComponent> card
    ) =>
        found.Count switch
        {
            0 => null,
            _ => new NMCarousel().WithId(id).WithTitle(title).WithItems(found.Select(card)),
        };

    // The track card is the kit's music card with the artist under the name and a link to its album.
    // Kit type owed: track-row name, artists, album, album cover, duration, favorite, quality.
    public static NMMusicCard Track(MusicTrackRow row)
    {
        NMMusicCard card = new NMMusicCard()
            .WithKind(TrackKind)
            .WithId(row.Id.ToString())
            .WithShows(Shown.As(TrackKind, row.Id.ToString()))
            .WithTitle(NoMercy.Rune.Words.Verbatim(row.Name));

        if (row.Artist is not null)
            card = card.WithSubtitle(NoMercy.Rune.Words.Verbatim(row.Artist));
        if (row.AlbumId is { } album)
            card = card.WithLink($"/music/albums/{album}");
        if (MusicStartPageController.Served(row.Cover) is { } cover)
            card = card.WithCover(cover);
        if (KitPalette.OfStored(row.ColorPalette) is { } palette)
            card = card.WithColorPalette(palette);

        return card;
    }
}
