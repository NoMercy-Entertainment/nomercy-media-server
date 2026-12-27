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

using System.Linq.Expressions;
using Microsoft.EntityFrameworkCore;
using NoMercy.Database.Models.Music;

namespace NoMercy.Database.Queries.Music;

// The heads and the card rows of the detail pages.
public sealed partial class MusicDetailQueries
{
    public async Task<MusicHeadRow?> AlbumHead(Guid userId, Guid id, CancellationToken ct) =>
        await AlbumHeadWithoutArtists(userId, id, ct) switch
        {
            null => null,
            { } head => head with { Artists = await AlbumArtists(id, ct) },
        };

    private async Task<List<MusicRef>> AlbumArtists(Guid albumId, CancellationToken ct)
    {
        await using MediaContext context = await contextFactory.CreateDbContextAsync(ct);

        List<Artist> artists = await context
            .AlbumArtist.AsNoTracking()
            .Where(link => link.AlbumId == albumId)
            .Select(link => link.Artist)
            .OrderBy(artist => artist.Name)
            .ToListAsync(ct);

        return
        [
            .. artists.Select(artist => new MusicRef(
                artist.Id.ToString(),
                artist.Name,
                artist.Cover
            )),
        ];
    }

    private Task<MusicHeadRow?> AlbumHeadWithoutArtists(
        Guid userId,
        Guid id,
        CancellationToken ct
    ) =>
        Head(
            context =>
                context
                    .Albums.Where(album => album.Id == id)
                    .Where(album => album.Library.LibraryUsers.Any(link => link.UserId == userId))
                    .Select(album => new MusicHeadRow(
                        MusicKind.Album,
                        album.Id.ToString(),
                        album.Name,
                        album.Cover,
                        album.Description,
                        album.AlbumUser.Any(link => link.UserId == userId),
                        album._colorPalette,
                        album.Year == 0 ? null : album.Year
                    )),
            ct
        );

    public Task<MusicHeadRow?> ArtistHead(Guid userId, Guid id, CancellationToken ct) =>
        Head(
            context =>
                context
                    .Artists.Where(artist => artist.Id == id)
                    .Where(artist => artist.Library.LibraryUsers.Any(link => link.UserId == userId))
                    .Select(artist => new MusicHeadRow(
                        MusicKind.Artist,
                        artist.Id.ToString(),
                        artist.Name,
                        artist.Cover,
                        artist.Description,
                        artist.ArtistUser.Any(link => link.UserId == userId),
                        artist._colorPalette,
                        // Today's artist head shows the year of its first track, never its own.
                        null
                    )),
            ct
        );

    public Task<MusicHeadRow?> PlaylistHead(Guid userId, Guid id, CancellationToken ct) =>
        Head(
            context =>
                context
                    .Playlists.Where(playlist => playlist.Id == id && playlist.UserId == userId)
                    .Select(playlist => new MusicHeadRow(
                        MusicKind.Playlist,
                        playlist.Id.ToString(),
                        playlist.Name,
                        playlist.Cover,
                        playlist.Description,
                        false,
                        playlist._colorPalette,
                        null
                    )),
            ct
        );

    public async Task<MusicHeadRow?> GenreHead(Guid userId, Guid id, CancellationToken ct) =>
        await GenreHeadWithoutCover(userId, id, ct) switch
        {
            null => null,
            { } head => head with { Cover = await GenreCover(userId, id, ct) },
        };

    // A genre has no image of its own: it shows the cover of its first album, oldest first.
    private async Task<string?> GenreCover(Guid userId, Guid id, CancellationToken ct)
    {
        await using MediaContext context = await contextFactory.CreateDbContextAsync(ct);

        List<string?> covers = await context
            .AlbumMusicGenre.AsNoTracking()
            .Where(link => link.MusicGenreId == id)
            .Where(link => link.Album.Library.LibraryUsers.Any(member => member.UserId == userId))
            .Where(link => link.Album.Cover != null && link.Album.Cover != "")
            .OrderBy(link => link.Album.CreatedAt)
            .ThenBy(link => link.Album.Name)
            .Select(link => link.Album.Cover)
            .Take(1)
            .ToListAsync(ct);

        return covers.FirstOrDefault();
    }

    private Task<MusicHeadRow?> GenreHeadWithoutCover(Guid userId, Guid id, CancellationToken ct) =>
        Head(
            context =>
                context
                    .MusicGenres.Where(genre => genre.Id == id)
                    .Where(VisibleGenre(userId))
                    .Select(genre => new MusicHeadRow(
                        MusicKind.Genre,
                        genre.Id.ToString(),
                        genre.Name,
                        null,
                        null,
                        false,
                        null,
                        null
                    )),
            ct
        );

    /// <summary>The albums of an artist with a playable track: oldest first.</summary>
    public Task<List<MusicCardRow>> ArtistAlbums(Guid userId, Guid id, CancellationToken ct) =>
        Albums(userId, context => AlbumsOf(context, id), ct);

    /// <summary>The albums of an artist that the user likes.</summary>
    public Task<List<MusicCardRow>> ArtistLikedAlbums(Guid userId, Guid id, CancellationToken ct) =>
        Albums(
            userId,
            context =>
                AlbumsOf(context, id)
                    .Where(album => album.AlbumUser.Any(link => link.UserId == userId)),
            ct
        );

    private static IQueryable<Album> AlbumsOf(MediaContext context, Guid artistId) =>
        context.AlbumArtist.Where(link => link.ArtistId == artistId).Select(link => link.Album);

    /// <summary>The albums that carry a track of the artist but are not the artist's own: one per name.</summary>
    public async Task<List<MusicCardRow>> ArtistFeaturedAlbums(
        Guid userId,
        Guid id,
        CancellationToken ct
    )
    {
        HashSet<string> own = [.. (await ArtistAlbums(userId, id, ct)).Select(card => card.Id)];
        List<MusicCardRow> carrying = await Albums(
            userId,
            context =>
                context
                    .ArtistTrack.Where(link => link.ArtistId == id)
                    .SelectMany(link => link.Track.AlbumTrack)
                    .Select(link => link.Album),
            ct
        );

        return
        [
            .. carrying
                .Where(card => !own.Contains(card.Id))
                .DistinctBy(card => UniqueNameKey(card.Name)),
        ];
    }

    /// <summary>The genres with a playable track that the user sees, by name; one letter, or all of them.</summary>
    public async Task<List<MusicCardRow>> Genres(Guid userId, string? letter, CancellationToken ct)
    {
        await using MediaContext context = await contextFactory.CreateDbContextAsync(ct);

        IQueryable<MusicGenre> genres = ListedGenres(context, userId);
        IQueryable<MusicGenre> inLetter = letter switch
        {
            null => genres,
            _ => genres.InLetter(genre => genre.Name, letter),
        };

        return await inLetter
            .OrderBy(genre => genre.Name)
            .ThenBy(genre => genre.Id)
            .Select(genre => new MusicCardRow(
                MusicKind.Genre,
                genre.Id.ToString(),
                genre.Name,
                null,
                null,
                null,
                genre.MusicGenreTracks.AsQueryable().Count(TrackAvailability.GenreTrackIsPlayable)
            ))
            .AsNoTracking()
            .AsSingleQuery()
            .ToListAsync(ct);
    }

    /// <summary>The letters that <see cref="Genres"/> has a card for.</summary>
    public async Task<List<string>> GenreLetters(Guid userId, CancellationToken ct)
    {
        await using MediaContext context = await contextFactory.CreateDbContextAsync(ct);

        return await ListedGenres(context, userId).LettersAsync(genre => genre.Name, ct);
    }

    private static IQueryable<MusicGenre> ListedGenres(MediaContext context, Guid userId) =>
        context
            .MusicGenres.Where(VisibleGenre(userId))
            .Where(genre =>
                genre.MusicGenreTracks.AsQueryable().Any(TrackAvailability.GenreTrackIsPlayable)
            );

    private static Expression<Func<MusicGenre, bool>> VisibleGenre(Guid userId) =>
        genre =>
            genre.AlbumMusicGenres.Any(link =>
                link.Album.Library.LibraryUsers.Any(member => member.UserId == userId)
            )
            || genre.ArtistMusicGenres.Any(link =>
                link.Artist.Library.LibraryUsers.Any(member => member.UserId == userId)
            );

    private async Task<MusicHeadRow?> Head(
        Func<MediaContext, IQueryable<MusicHeadRow>> head,
        CancellationToken ct
    )
    {
        await using MediaContext context = await contextFactory.CreateDbContextAsync(ct);

        return await head(context).AsNoTracking().AsSingleQuery().FirstOrDefaultAsync(ct);
    }

    private async Task<List<MusicCardRow>> Albums(
        Guid userId,
        Func<MediaContext, IQueryable<Album>> albums,
        CancellationToken ct
    )
    {
        await using MediaContext context = await contextFactory.CreateDbContextAsync(ct);

        List<MusicCardRow> rows = await albums(context)
            .Where(album => album.Library.LibraryUsers.Any(link => link.UserId == userId))
            .Playable()
            .OrderBy(album => album.Year)
            .ThenBy(album => album.Id)
            .AsCards()
            .AsNoTracking()
            .AsSingleQuery()
            .ToListAsync(ct);

        return [.. rows.DistinctBy(row => row.Id)];
    }
}
