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

using Microsoft.EntityFrameworkCore;
using NoMercy.Database.Models.Music;
using NoMercy.Database.Queries.Libraries;

namespace NoMercy.Database.Queries.Music;

/// <summary>
/// The rows of the music start page, each one query of flat card rows.
/// The caller says who asks and how many cards one row holds.
/// </summary>
public sealed class MusicQueries(IDbContextFactory<MediaContext> contextFactory)
{
    /// <summary>The artist the user played most, or null.</summary>
    public Task<MusicCardRow?> TopArtist(Guid userId, CancellationToken ct) =>
        First(context => context.PlayedArtists(userId).MostPlayed(MusicKind.Artist), ct);

    /// <summary>The album the user played most, or null.</summary>
    public Task<MusicCardRow?> TopAlbum(Guid userId, CancellationToken ct) =>
        First(context => context.PlayedAlbums(userId).MostPlayed(MusicKind.Album), ct);

    /// <summary>The user's own playlist they played most, or null.</summary>
    public Task<MusicCardRow?> TopPlaylist(Guid userId, CancellationToken ct) =>
        First(context => context.PlayedPlaylists(userId).MostPlayed(MusicKind.Playlist), ct);

    /// <summary>The artists the user liked, by name.</summary>
    public async Task<List<MusicCardRow>> FavoriteArtists(
        Guid userId,
        int rowSize,
        CancellationToken ct
    )
    {
        await using MediaContext context = await contextFactory.CreateDbContextAsync(ct);

        List<MusicCardRow> artists = await context
            .ArtistUser.Where(like => like.UserId == userId)
            .Select(like => like.Artist)
            .Playable()
            .OrderBy(artist => artist.Name)
            .ThenBy(artist => artist.Id)
            .Take(rowSize)
            .AsCards()
            .AsNoTracking()
            .AsSingleQuery()
            .ToListAsync(ct);

        return await ArtistCardCovers.FillAsync(context, artists, ct);
    }

    /// <summary>The albums the user liked, by name.</summary>
    public Task<List<MusicCardRow>> FavoriteAlbums(
        Guid userId,
        int rowSize,
        CancellationToken ct
    ) =>
        Row(
            context =>
                context
                    .AlbumUser.Where(like => like.UserId == userId)
                    .Select(like => like.Album)
                    .Playable()
                    .OrderBy(album => album.Name)
                    .ThenBy(album => album.Id)
                    .Take(rowSize)
                    .AsCards(),
            ct
        );

    /// <summary>The user's playlists, by name.</summary>
    public Task<List<MusicCardRow>> Playlists(Guid userId, int rowSize, CancellationToken ct) =>
        Row(
            context =>
                context
                    .Playlists.Where(playlist => playlist.UserId == userId)
                    .OrderBy(playlist => playlist.Name)
                    .ThenBy(playlist => playlist.Id)
                    .Take(rowSize)
                    .AsCards(),
            ct
        );

    /// <summary>The playable albums the user played last, the latest play first.</summary>
    public async Task<List<MusicCardRow>> RecentlyPlayedAlbums(
        Guid userId,
        int rowSize,
        CancellationToken ct
    )
    {
        await using MediaContext context = await contextFactory.CreateDbContextAsync(ct);

        List<Guid> albumIds = await LastPlayedAlbumIds(context, userId, ct);
        List<MusicCardRow> cards = await context
            .Albums.AsNoTracking()
            .Where(album => albumIds.Contains(album.Id))
            .Playable()
            .AsCards()
            .ToListAsync(ct);

        return [.. cards.OrderBy(card => albumIds.IndexOf(Guid.Parse(card.Id))).Take(rowSize)];
    }

    /// <summary>The newest playable artists of the user's libraries that have a cover.</summary>
    public Task<List<MusicCardRow>> NewestArtists(Guid userId, int rowSize, CancellationToken ct) =>
        Row(
            context =>
                context
                    .Artists.ForUser(userId)
                    .Where(artist => artist.Cover != null && artist.Cover != "")
                    .Playable()
                    .OrderByDescending(artist => artist.CreatedAt)
                    .ThenBy(artist => artist.Id)
                    .Take(rowSize)
                    .AsCards(),
            ct
        );

    /// <summary>The newest playable albums of the user's libraries that have a cover.</summary>
    public Task<List<MusicCardRow>> NewestAlbums(Guid userId, int rowSize, CancellationToken ct) =>
        Row(
            context =>
                context
                    .Albums.ForUser(userId)
                    .Where(album => album.Cover != null && album.Cover != "")
                    .Playable()
                    .OrderByDescending(album => album.CreatedAt)
                    .ThenBy(album => album.Id)
                    .Take(rowSize)
                    .AsCards(),
            ct
        );

    /// <summary>The genres with the most playable tracks, of those whose page the user can open.</summary>
    public Task<List<MusicCardRow>> BiggestGenres(Guid userId, int rowSize, CancellationToken ct) =>
        Row(
            context =>
                context
                    .MusicGenres.InLibrariesOfUser(userId)
                    .Select(genre => new
                    {
                        genre.Id,
                        genre.Name,
                        Tracks = genre
                            .MusicGenreTracks.AsQueryable()
                            .Count(TrackAvailability.GenreTrackIsPlayable),
                    })
                    .Where(genre => genre.Tracks > 0)
                    .OrderByDescending(genre => genre.Tracks)
                    .ThenBy(genre => genre.Id)
                    .Take(rowSize)
                    .Select(genre => new MusicCardRow(
                        MusicKind.Genre,
                        genre.Id.ToString(),
                        genre.Name,
                        null,
                        null,
                        null,
                        genre.Tracks
                    )),
            ct
        );

    // Step one of two, as SQLite cannot take the latest play per album inside one projection.
    private static Task<List<Guid>> LastPlayedAlbumIds(
        MediaContext context,
        Guid userId,
        CancellationToken ct
    ) =>
        context
            .MusicPlays.AsNoTracking()
            .Where(play => play.UserId == userId)
            .Join(
                context.AlbumTrack,
                play => play.TrackId,
                link => link.TrackId,
                (play, link) => new { link.AlbumId, play.CreatedAt }
            )
            .GroupBy(played => played.AlbumId)
            .Select(group => new
            {
                AlbumId = group.Key,
                Last = group.Max(played => played.CreatedAt),
            })
            .OrderByDescending(played => played.Last)
            .ThenBy(played => played.AlbumId)
            .Select(played => played.AlbumId)
            .ToListAsync(ct);

    private Task<List<MusicCardRow>> Row(
        Func<MediaContext, IQueryable<MusicCardRow>> cards,
        CancellationToken ct
    ) => Read(cards, query => query.ToListAsync(ct), ct);

    private Task<MusicCardRow?> First(
        Func<MediaContext, IQueryable<MusicCardRow>> cards,
        CancellationToken ct
    ) => Read(cards, query => query.FirstOrDefaultAsync(ct), ct);

    // One command per read: flat cards in one query.
    private async Task<T> Read<T>(
        Func<MediaContext, IQueryable<MusicCardRow>> cards,
        Func<IQueryable<MusicCardRow>, Task<T>> read,
        CancellationToken ct
    )
    {
        await using MediaContext context = await contextFactory.CreateDbContextAsync(ct);

        return await read(cards(context).AsNoTracking().AsSingleQuery());
    }
}
