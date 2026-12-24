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

using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using NoMercy.Database.Queries.Music;
using NoMercy.Kit.Own;
using NoMercy.Pages.Media.Changes;
using NoMercy.Rune;
using Library = NoMercy.Database.Models.Libraries.Library;

namespace NoMercy.Pages.Media.Music;

/// <summary>
/// One artist as a Rune page, beside today's GET /music/artists/{id}. A desktop gets a banner over tabs; the
/// other screens get the head, the tracks and a row per kind of album.
/// </summary>
[Tags("Music")]
[Page("pages/music/artists/{id}")]
public class ArtistPageController(MusicDetailQueries queries) : MusicTracksPage(queries)
{
    public const string AlbumsTitle = "Albums";
    public const string FeaturedTitle = "Featured on";
    public const string LikedTitle = "Liked albums";

    protected override Task<MusicHeadRow?> HeadRow(Guid id) =>
        Queries.ArtistHead(UserId, id, Aborted);

    protected override MusicTrackList ListOf(Guid id) => MusicTrackList.Artist(id);

    protected override Task<List<MusicTrackLine>> Lines(Guid id) =>
        Queries.ArtistTracks(UserId, id, Aborted);

    [Slot(Order = AbovePageSlots)]
    [ShowFor(Screen.Desktop)]
    [NotFoundWhenEmpty]
    [UpdateOn<MusicLike>]
    [UpdateOn<Library>]
    [Words(MusicListActions.PlayTitle, MusicListActions.QueueTitle)]
    public async Task<NMMusicHead?> Banner(string id)
    {
        Guid artistId = IdOf(id);

        return await HeadRow(artistId) switch
        {
            null => null,
            { } row => MusicHeads.Banner(
                row,
                ListOf(artistId),
                await Lines(artistId),
                await Queries.ArtistBanner(artistId, Aborted)
            ),
        };
    }

    [Slot(Order = AbovePageSlots)]
    [ShowFor(Screen.Desktop)]
    [UpdateOn<MusicLike>]
    [UpdateOn<Library>]
    [Words(
        ArtistPanels.HomeTitle,
        ArtistPanels.AlbumsTitle,
        ArtistPanels.FeaturedTitle,
        ArtistPanels.PlaylistsTitle,
        ArtistPanels.AboutTitle,
        ArtistPanels.MostPlayedTitle,
        ArtistPanels.AllSongsTitle,
        ArtistPanels.GuestsTitle
    )]
    public async Task<NMTabPanels?> Panels(string id) =>
        await HeadRow(IdOf(id)) switch
        {
            null => null,
            { } row => ArtistPanels.Of(await Facts(row, IdOf(id))),
        };

    [ShowFor(Screen.Phone, Screen.Tablet, Screen.Tv, Screen.Cast)]
    public override Task<NMMusicHead?> Head(string id) => base.Head(id);

    [ShowFor(Screen.Phone, Screen.Tablet, Screen.Tv, Screen.Cast)]
    public override Task<NMTrackList?> Tracks(string id) => base.Tracks(id);

    [Slot]
    [ShowFor(Screen.Phone, Screen.Tablet, Screen.Tv, Screen.Cast)]
    [UpdateOn<Library>]
    [Words(AlbumsTitle)]
    public async Task<NMCarousel?> Albums(string id) =>
        MusicCarousels.From(
            "albums",
            AlbumsTitle,
            await Queries.ArtistAlbums(UserId, IdOf(id), Aborted)
        );

    [Slot]
    [ShowFor(Screen.Phone, Screen.Tablet, Screen.Tv, Screen.Cast)]
    [UpdateOn<Library>]
    [Words(FeaturedTitle)]
    public async Task<NMCarousel?> Featured(string id) =>
        MusicCarousels.From(
            "featured",
            FeaturedTitle,
            await Queries.ArtistFeaturedAlbums(UserId, IdOf(id), Aborted)
        );

    [Slot]
    [ShowFor(Screen.Phone, Screen.Tablet, Screen.Tv, Screen.Cast)]
    [UpdateOn<MusicLike>]
    [Words(LikedTitle)]
    public async Task<NMCarousel?> LikedAlbums(string id) =>
        MusicCarousels.From(
            "liked",
            LikedTitle,
            await Queries.ArtistLikedAlbums(UserId, IdOf(id), Aborted)
        );

    private async Task<ArtistFacts> Facts(MusicHeadRow head, Guid id)
    {
        List<MusicTrackLine> lines = await Lines(id);

        return new(head, ListOf(id), lines)
        {
            Genres = await Queries.ArtistGenres(id, Aborted),
            Guests = await Queries.Guests(id, lines, Aborted),
            Albums = await Queries.ArtistAlbums(UserId, id, Aborted),
            Featured = await Queries.ArtistFeaturedAlbums(UserId, id, Aborted),
            LikedAlbums = await Queries.ArtistLikedAlbums(UserId, id, Aborted),
        };
    }
}
