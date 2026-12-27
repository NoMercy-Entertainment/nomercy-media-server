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
using NoMercy.NmSystem.Extensions;
using NoMercy.Pages.Media.Cards;
using NoMercy.Rune;

namespace NoMercy.Pages.Media.Music;

/// <summary>The head of a music page: its kind, name, cover and colors, and what its tracks add up to.</summary>
public static class MusicHeads
{
    public const string AlbumKind = "common.album";
    public const string ArtistKind = "common.artist";
    public const string PlaylistKind = "common.playlist";
    public const string GenreKind = "common.genre";
    public const string TrackKind = "common.track";
    public const string LikedTitle = "music.favorite_tracks";

    public static NMMusicHead Of(
        MusicHeadRow row,
        MusicTrackList list,
        IReadOnlyList<MusicTrackLine> lines
    )
    {
        NMMusicHead head = Counted(list, lines)
            .WithKind(KindOf(row.Kind))
            .WithTitle(Words.Verbatim(NameOf(row)));
        head = HeadOptional.Set(head, row.Description, (own, text) => own.WithDescription(text));
        head = HeadOptional.Set(head, MusicStartPageController.Served(row.Cover), (own, cover) =>
            own.WithCover(cover)
        );

        if (KitPalette.OfStored(row.ColorPalette) is { } palette)
            head = head.WithColorPalette(palette);
        if ((row.Year ?? YearOfFirst(lines)) is { } year)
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

    private static NMMusicHead Counted(MusicTrackList list, IReadOnlyList<MusicTrackLine> lines) =>
        new NMMusicHead()
            .WithShows(list.Shows)
            .WithTrackCount(lines.Count)
            .WithDuration(lines.Sum(line => line.Seconds ?? 0))
            .WithLink(list.Link.OriginalString);

    /// <summary>The name as the page writes it: the store keeps genre names in lower case.</summary>
    public static string NameOf(MusicHeadRow row) =>
        row.Kind switch
        {
            MusicKind.Genre => row.Name.ToTitleCase(),
            _ => row.Name,
        };

    // As today's app: the year of the first track's album, not the date of the track.
    private static int? YearOfFirst(IReadOnlyList<MusicTrackLine> lines) =>
        lines.FirstOrDefault()?.AlbumYear;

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
