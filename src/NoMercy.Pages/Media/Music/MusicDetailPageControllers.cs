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

using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using NoMercy.Authorization;
using NoMercy.Database.Queries.Music;
using NoMercy.Kit.Own;
using NoMercy.Pages.Media.Cards;
using NoMercy.Pages.Media.Changes;
using NoMercy.Pages.Media.Grids;
using NoMercy.Rune;
using Library = NoMercy.Database.Models.Libraries.Library;
using Playlist = NoMercy.Database.Models.Music.Playlist;

namespace NoMercy.Pages.Media.Music;

/// <summary>The shared parts of a music detail page: who asks, and the id the route names.</summary>
[Authorize(Policy = MediaPermissionKeys.MusicRead)]
public abstract class MusicDetailPage(MusicDetailQueries queries) : MediaPage
{
    protected MusicDetailQueries Queries { get; } = queries;

    protected Guid UserId => ClientInfo.Account.UserId();

    // An id that is no Guid names nothing, as the empty Guid does.
    protected static Guid IdOf(string id) =>
        Guid.TryParse(id, out Guid parsed) switch
        {
            true => parsed,
            false => Guid.Empty,
        };

    protected static NMHomeCard? HeadOf(MusicHeadRow? row) =>
        row switch
        {
            null => null,
            _ => MusicHeads.From(row),
        };

    protected static async Task<NMContainer?> TracksOf(
        MusicTrackList source,
        Task<List<MusicTrackLine>> lines
    ) => MusicTrackRows.List("tracks", source, await lines);

    protected static async Task<NMEmptyState?> NothingOf(Task<List<MusicTrackLine>> lines) =>
        (await lines).Count switch
        {
            0 => OffsetGridPage.NothingYet(),
            _ => null,
        };
}

/// <summary>A detail page with one track list that follows the likes and the libraries.</summary>
public abstract class MusicTracksPage(MusicDetailQueries queries) : MusicDetailPage(queries)
{
    protected abstract MusicTrackList ListOf(Guid id);

    protected abstract Task<List<MusicTrackLine>> Lines(Guid id);

    [Slot]
    [UpdateOn<MusicLike>]
    [UpdateOn<Library>]
    public Task<NMContainer?> Tracks(string id) => TracksOf(ListOf(IdOf(id)), Lines(IdOf(id)));

    [Slot]
    [UpdateOn<MusicLike>]
    [UpdateOn<Library>]
    [Words(OffsetGridPage.NothingTitle, OffsetGridPage.NothingMessage)]
    public Task<NMEmptyState?> NothingToShow(string id) => NothingOf(Lines(IdOf(id)));
}

/// <summary>An album or artist page: the kit info head, then the tracks.</summary>
public abstract class MusicInfoPage(MusicDetailQueries queries) : MusicTracksPage(queries)
{
    protected abstract Task<MusicInfoRow?> InfoRow(Guid id);

    [Slot]
    [NotFoundWhenEmpty]
    [UpdateOn<MusicLike>]
    public async Task<NMInfoHead?> Head(string id) =>
        await InfoRow(IdOf(id)) switch
        {
            null => null,
            { } info => MusicHeads.Info(info),
        };
}

/// <summary>One album as a Rune page, beside today's GET /music/albums/{id}: its head, then its tracks.</summary>
[Tags("Music")]
[Page("pages/music/albums/{id}")]
public class AlbumPageController(MusicDetailQueries queries) : MusicInfoPage(queries)
{
    protected override Task<MusicInfoRow?> InfoRow(Guid id) =>
        Queries.AlbumInfo(UserId, id, Aborted);

    protected override MusicTrackList ListOf(Guid id) => MusicTrackList.Album(id);

    protected override Task<List<MusicTrackLine>> Lines(Guid id) =>
        Queries.AlbumTracks(UserId, id, Aborted);
}

/// <summary>
/// One artist as a Rune page, beside today's GET /music/artists/{id}: the head, the top tracks, the albums,
/// the albums the artist only plays on, and the albums the user likes.
/// </summary>
[Tags("Music")]
[Page("pages/music/artists/{id}")]
public class ArtistPageController(MusicDetailQueries queries) : MusicInfoPage(queries)
{
    public const string AlbumsTitle = "Albums";
    public const string FeaturedTitle = "Featured on";
    public const string LikedTitle = "Liked albums";

    protected override Task<MusicInfoRow?> InfoRow(Guid id) =>
        Queries.ArtistInfo(UserId, id, Aborted);

    protected override MusicTrackList ListOf(Guid id) => MusicTrackList.Artist(id);

    protected override Task<List<MusicTrackLine>> Lines(Guid id) =>
        Queries.ArtistTracks(UserId, id, Aborted);

    [Slot]
    [UpdateOn<Library>]
    [Words(AlbumsTitle)]
    public async Task<NMCarousel?> Albums(string id) =>
        MusicCarousels.From(
            "albums",
            AlbumsTitle,
            await Queries.ArtistAlbums(UserId, IdOf(id), Aborted)
        );

    [Slot]
    [UpdateOn<Library>]
    [Words(FeaturedTitle)]
    public async Task<NMCarousel?> Featured(string id) =>
        MusicCarousels.From(
            "featured",
            FeaturedTitle,
            await Queries.ArtistFeaturedAlbums(UserId, IdOf(id), Aborted)
        );

    [Slot]
    [UpdateOn<MusicLike>]
    [Words(LikedTitle)]
    public async Task<NMCarousel?> LikedAlbums(string id) =>
        MusicCarousels.From(
            "liked",
            LikedTitle,
            await Queries.ArtistLikedAlbums(UserId, IdOf(id), Aborted)
        );
}

/// <summary>One playlist as a Rune page, beside today's GET /music/playlists/{id}: its head, then its tracks.</summary>
[Tags("Music")]
[Page("pages/music/playlists/{id}")]
public class PlaylistPageController(MusicDetailQueries queries) : MusicDetailPage(queries)
{
    [Slot]
    [NotFoundWhenEmpty]
    [UpdateOn<Playlist>]
    public async Task<NMHomeCard?> Head(string id) =>
        HeadOf(await Queries.PlaylistHead(UserId, IdOf(id), Aborted));

    [Slot]
    [UpdateOn<Playlist>]
    [UpdateOn<MusicLike>]
    public Task<NMContainer?> Tracks(string id) =>
        TracksOf(
            MusicTrackList.Playlist(IdOf(id)),
            Queries.PlaylistTracks(UserId, IdOf(id), Aborted)
        );

    [Slot]
    [UpdateOn<Playlist>]
    [UpdateOn<MusicLike>]
    [Words(OffsetGridPage.NothingTitle, OffsetGridPage.NothingMessage)]
    public Task<NMEmptyState?> NothingToShow(string id) =>
        NothingOf(Queries.PlaylistTracks(UserId, IdOf(id), Aborted));
}

/// <summary>The tracks the user likes as a Rune page, beside today's GET /music/tracks.</summary>
[Tags("Music")]
[Page("pages/music/tracks")]
public class LikedTracksPageController(MusicDetailQueries queries) : MusicDetailPage(queries)
{
    [Slot]
    [UpdateOn<MusicLike>]
    public Task<NMContainer?> Tracks() =>
        TracksOf(MusicTrackList.Favorites(UserId), Queries.LikedTracks(UserId, Aborted));

    [Slot]
    [UpdateOn<MusicLike>]
    [Words(OffsetGridPage.NothingTitle, OffsetGridPage.NothingMessage)]
    public Task<NMEmptyState?> NothingToShow() => NothingOf(Queries.LikedTracks(UserId, Aborted));
}

/// <summary>One genre as a Rune page, beside today's GET /music/genres/{id}: its head, then its tracks.</summary>
[Tags("Music")]
[Page("pages/music/genres/{id}")]
public class GenrePageController(MusicDetailQueries queries) : MusicTracksPage(queries)
{
    [Slot]
    [NotFoundWhenEmpty]
    [UpdateOn<MusicLike>]
    public async Task<NMHomeCard?> Head(string id) =>
        HeadOf(await Queries.GenreHead(UserId, IdOf(id), Aborted));

    protected override MusicTrackList ListOf(Guid id) => MusicTrackList.Genre(id);

    protected override Task<List<MusicTrackLine>> Lines(Guid id) =>
        Queries.GenreTracks(UserId, id, Aborted);
}

/// <summary>Every genre with tracks the user may play, beside today's GET /music/genres.</summary>
[Tags("Music")]
[Page("pages/music/genres")]
public class GenresPageController(MusicDetailQueries queries) : MusicGenresPage(queries);

/// <summary>The genres under one letter, beside today's GET /music/genres/letter/{letter}.</summary>
[Tags("Music")]
[Page("pages/music/genres/letter/{letter}")]
public class GenresLetterPageController(MusicDetailQueries queries) : MusicGenresPage(queries);

/// <summary>The genre cards as one grid; a letter narrows it, and a genre name shows once.</summary>
[Authorize(Policy = MediaPermissionKeys.MusicRead)]
public abstract class MusicGenresPage(MusicDetailQueries queries) : OffsetGridPage
{
    [Slot]
    [UpdateOn<Library>]
    public Task<NMGrid?> Grid(string? letter = null, string? after = null) =>
        GridOf(
            "genres",
            after,
            Rows(letter),
            MusicStartPageController.GenreCard,
            letter switch
            {
                null => null,
                _ => Words.Verbatim(letter),
            }
        );

    [Slot]
    [UpdateOn<Library>]
    [Words(NothingTitle, NothingMessage)]
    public Task<NMEmptyState?> NothingToShow(string? letter = null) => NothingOf(Rows(letter));

    private RowPart<MusicCardRow> Rows(string? letter) =>
        InMemory(async () =>
            Distinct(await queries.Genres(ClientInfo.Account.UserId(), letter, Aborted))
        );

    // Two genres whose names differ only in case are one genre to the user.
    private static List<MusicCardRow> Distinct(List<MusicCardRow> genres) =>
        [.. genres.DistinctBy(genre => genre.Name.ToLowerInvariant())];
}
