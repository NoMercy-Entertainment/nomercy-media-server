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

namespace NoMercy.Database.Queries.Music;

/// <summary>
/// The rows of the music start page, each one query of flat card rows.
/// The caller says who asks and how many cards one row holds.
/// </summary>
public sealed class MusicQueries(IDbContextFactory<MediaContext> contextFactory)
{
    /// <summary>The artist the user played most, or null.</summary>
    public async Task<MusicCardRow?> TopArtist(Guid userId, CancellationToken ct)
    {
        await using MediaContext context = await contextFactory.CreateDbContextAsync(ct);

        return await context
            .MusicPlays.Where(play => play.UserId == userId)
            .SelectMany(play => play.Track.ArtistTrack)
            .Where(link =>
                link.Artist.ArtistTrack.AsQueryable().Any(TrackAvailability.ArtistTrackIsPlayable)
            )
            .GroupBy(link => new
            {
                link.Artist.Id,
                link.Artist.Name,
                link.Artist.Cover,
                link.Artist._colorPalette,
            })
            .OrderByDescending(group => group.Count())
            .ThenBy(group => group.Key.Id)
            .Select(group => new MusicCardRow(
                MusicKind.Artist,
                group.Key.Id.ToString(),
                group.Key.Name,
                group.Key.Cover,
                group.Key._colorPalette,
                null,
                group.Count()
            ))
            .AsNoTracking()
            .AsSingleQuery()
            .FirstOrDefaultAsync(ct);
    }

    /// <summary>The album the user played most, or null.</summary>
    public async Task<MusicCardRow?> TopAlbum(Guid userId, CancellationToken ct)
    {
        await using MediaContext context = await contextFactory.CreateDbContextAsync(ct);

        return await context
            .MusicPlays.Where(play => play.UserId == userId)
            .SelectMany(play => play.Track.AlbumTrack)
            .Where(link =>
                link.Album.AlbumTrack.AsQueryable().Any(TrackAvailability.AlbumTrackIsPlayable)
            )
            .GroupBy(link => new
            {
                link.Album.Id,
                link.Album.Name,
                link.Album.Cover,
                link.Album._colorPalette,
            })
            .OrderByDescending(group => group.Count())
            .ThenBy(group => group.Key.Id)
            .Select(group => new MusicCardRow(
                MusicKind.Album,
                group.Key.Id.ToString(),
                group.Key.Name,
                group.Key.Cover,
                group.Key._colorPalette,
                null,
                group.Count()
            ))
            .AsNoTracking()
            .AsSingleQuery()
            .FirstOrDefaultAsync(ct);
    }

    /// <summary>The user's own playlist they played most, or null.</summary>
    public async Task<MusicCardRow?> TopPlaylist(Guid userId, CancellationToken ct)
    {
        await using MediaContext context = await contextFactory.CreateDbContextAsync(ct);

        return await context
            .MusicPlays.SelectMany(play => play.Track.PlaylistTrack)
            .Where(link => link.Playlist.UserId == userId)
            .GroupBy(link => new
            {
                link.Playlist.Id,
                link.Playlist.Name,
                link.Playlist.Cover,
                link.Playlist._colorPalette,
            })
            .OrderByDescending(group => group.Count())
            .ThenBy(group => group.Key.Id)
            .Select(group => new MusicCardRow(
                MusicKind.Playlist,
                group.Key.Id.ToString(),
                group.Key.Name,
                group.Key.Cover,
                group.Key._colorPalette,
                null,
                group.Count()
            ))
            .AsNoTracking()
            .AsSingleQuery()
            .FirstOrDefaultAsync(ct);
    }

    /// <summary>The artists the user liked, by name.</summary>
    public async Task<List<MusicCardRow>> FavoriteArtists(
        Guid userId,
        int rowSize,
        CancellationToken ct
    )
    {
        await using MediaContext context = await contextFactory.CreateDbContextAsync(ct);

        return await context
            .ArtistUser.Where(like => like.UserId == userId)
            .Select(like => like.Artist)
            .Where(artist =>
                artist.ArtistTrack.AsQueryable().Any(TrackAvailability.ArtistTrackIsPlayable)
            )
            .OrderBy(artist => artist.Name)
            .ThenBy(artist => artist.Id)
            .Take(rowSize)
            .Select(artist => new MusicCardRow(
                MusicKind.Artist,
                artist.Id.ToString(),
                artist.Name,
                artist.Cover,
                artist._colorPalette,
                artist.Disambiguation,
                artist.ArtistTrack.AsQueryable().Count(TrackAvailability.ArtistTrackIsPlayable)
            ))
            .AsNoTracking()
            .AsSingleQuery()
            .ToListAsync(ct);
    }

    /// <summary>The albums the user liked, by name.</summary>
    public async Task<List<MusicCardRow>> FavoriteAlbums(
        Guid userId,
        int rowSize,
        CancellationToken ct
    )
    {
        await using MediaContext context = await contextFactory.CreateDbContextAsync(ct);

        return await context
            .AlbumUser.Where(like => like.UserId == userId)
            .Select(like => like.Album)
            .Where(album =>
                album.AlbumTrack.AsQueryable().Any(TrackAvailability.AlbumTrackIsPlayable)
            )
            .OrderBy(album => album.Name)
            .ThenBy(album => album.Id)
            .Take(rowSize)
            .Select(album => new MusicCardRow(
                MusicKind.Album,
                album.Id.ToString(),
                album.Name,
                album.Cover,
                album._colorPalette,
                album
                    .AlbumArtist.OrderBy(link => link.Artist.Name)
                    .Select(link => link.Artist.Name)
                    .FirstOrDefault(),
                album.AlbumTrack.AsQueryable().Count(TrackAvailability.AlbumTrackIsPlayable)
            ))
            .AsNoTracking()
            .AsSingleQuery()
            .ToListAsync(ct);
    }

    /// <summary>The user's playlists, by name.</summary>
    public async Task<List<MusicCardRow>> Playlists(Guid userId, int rowSize, CancellationToken ct)
    {
        await using MediaContext context = await contextFactory.CreateDbContextAsync(ct);

        return await context
            .Playlists.Where(playlist => playlist.UserId == userId)
            .OrderBy(playlist => playlist.Name)
            .ThenBy(playlist => playlist.Id)
            .Take(rowSize)
            .Select(playlist => new MusicCardRow(
                MusicKind.Playlist,
                playlist.Id.ToString(),
                playlist.Name,
                playlist.Cover,
                playlist._colorPalette,
                playlist.Description,
                playlist.Tracks.AsQueryable().Count(TrackAvailability.PlaylistTrackIsPlayable)
            ))
            .AsNoTracking()
            .AsSingleQuery()
            .ToListAsync(ct);
    }

    /// <summary>The newest playable artists that have a cover.</summary>
    public async Task<List<MusicCardRow>> NewestArtists(int rowSize, CancellationToken ct)
    {
        await using MediaContext context = await contextFactory.CreateDbContextAsync(ct);

        return await context
            .Artists.Where(artist =>
                artist.Cover != null
                && artist.Cover != ""
                && artist.ArtistTrack.AsQueryable().Any(TrackAvailability.ArtistTrackIsPlayable)
            )
            .OrderByDescending(artist => artist.CreatedAt)
            .ThenBy(artist => artist.Id)
            .Take(rowSize)
            .Select(artist => new MusicCardRow(
                MusicKind.Artist,
                artist.Id.ToString(),
                artist.Name,
                artist.Cover,
                artist._colorPalette,
                artist.Disambiguation,
                artist.ArtistTrack.AsQueryable().Count(TrackAvailability.ArtistTrackIsPlayable)
            ))
            .AsNoTracking()
            .AsSingleQuery()
            .ToListAsync(ct);
    }

    /// <summary>The newest playable albums that have a cover.</summary>
    public async Task<List<MusicCardRow>> NewestAlbums(int rowSize, CancellationToken ct)
    {
        await using MediaContext context = await contextFactory.CreateDbContextAsync(ct);

        return await context
            .Albums.Where(album =>
                album.Cover != null
                && album.Cover != ""
                && album.AlbumTrack.AsQueryable().Any(TrackAvailability.AlbumTrackIsPlayable)
            )
            .OrderByDescending(album => album.CreatedAt)
            .ThenBy(album => album.Id)
            .Take(rowSize)
            .Select(album => new MusicCardRow(
                MusicKind.Album,
                album.Id.ToString(),
                album.Name,
                album.Cover,
                album._colorPalette,
                album
                    .AlbumArtist.OrderBy(link => link.Artist.Name)
                    .Select(link => link.Artist.Name)
                    .FirstOrDefault(),
                album.AlbumTrack.AsQueryable().Count(TrackAvailability.AlbumTrackIsPlayable)
            ))
            .AsNoTracking()
            .AsSingleQuery()
            .ToListAsync(ct);
    }

    /// <summary>The genres with the most playable tracks.</summary>
    public async Task<List<MusicCardRow>> BiggestGenres(int rowSize, CancellationToken ct)
    {
        await using MediaContext context = await contextFactory.CreateDbContextAsync(ct);

        return await context
            .MusicGenres.Select(genre => new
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
            ))
            .AsNoTracking()
            .AsSingleQuery()
            .ToListAsync(ct);
    }
}
