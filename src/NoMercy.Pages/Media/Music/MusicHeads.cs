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
using KitColorPalette = NoMercy.Kit.ColorPalette;
using StoredColorPalette = NoMercy.Database.ColorPalette;

namespace NoMercy.Pages.Media.Music;

/// <summary>The head of a music page: its kind, name, cover and colors, and what its tracks add up to.</summary>
public static class MusicHeads
{
    public const string AlbumKind = "Album";
    public const string ArtistKind = "Artist";
    public const string PlaylistKind = "Playlist";
    public const string GenreKind = "Genre";
    public const string TrackKind = "Track";
    public const string LikedTitle = "Favorite Tracks";

    public static NMMusicHead Of(
        MusicHeadRow row,
        MusicTrackList list,
        IReadOnlyList<MusicTrackLine> lines
    )
    {
        NMMusicHead head = Counted(list, lines)
            .WithKind(KindOf(row.Kind))
            .WithTitle(Words.Verbatim(row.Name));
        head = HeadOptional.Set(head, row.Description, (own, text) => own.WithDescription(text));
        head = HeadOptional.Set(head, MusicStartPageController.Served(row.Cover), (own, cover) =>
            own.WithCover(cover)
        );

        if (PaletteOf(row) is { } palette)
            head = head.WithColorPalette(palette);
        if (row.Year is { } year)
            head = head.WithYear(year);
        if (row.Artists.Count > 0)
            head = head.WithArtists([.. row.Artists.Select(ArtistOf)]);

        return head;
    }

    /// <summary>The wide head of an artist on a desktop, with the buttons of the list in it.</summary>
    public static NMMusicHead Banner(
        MusicHeadRow row,
        MusicTrackList list,
        IReadOnlyList<MusicTrackLine> lines,
        string? picture
    )
    {
        NMMusicHead banner = Of(row with { Cover = picture }, list, lines)
            .WithLayout(MusicHeadLayout.Banner);

        return lines.Count switch
        {
            0 => banner,
            _ => banner.WithActions(MusicListActions.Of(list, lines[0].Id, row.Favorite)),
        };
    }

    /// <summary>The head of the tracks the user likes: it has no cover, so the kit draws a heart.</summary>
    public static NMMusicHead Liked(MusicTrackList list, IReadOnlyList<MusicTrackLine> lines) =>
        Counted(list, lines).WithKind(TrackKind).WithTitle(LikedTitle);

    public static KitColorPalette? PaletteOf(MusicHeadRow? row) =>
        StoredColorPalette.FromJsonOrNull(row?.ColorPalette) switch
        {
            null => null,
            { } palette => KitPalette.Of(palette),
        };

    private static NMMusicHead Counted(MusicTrackList list, IReadOnlyList<MusicTrackLine> lines) =>
        new NMMusicHead()
            .WithShows(list.Shows)
            .WithTrackCount(lines.Count)
            .WithDuration(lines.Sum(line => line.Seconds ?? 0))
            .WithLink(list.Link.OriginalString);

    private static MusicHeadArtist ArtistOf(MusicRef artist) =>
        new(
            artist.Id,
            artist.Name,
            $"/music/artists/{artist.Id}",
            MusicStartPageController.Served(artist.Cover)
        );

    private static Text KindOf(MusicKind kind) =>
        kind switch
        {
            MusicKind.Album => AlbumKind,
            MusicKind.Artist => ArtistKind,
            MusicKind.Playlist => PlaylistKind,
            _ => GenreKind,
        };
}
