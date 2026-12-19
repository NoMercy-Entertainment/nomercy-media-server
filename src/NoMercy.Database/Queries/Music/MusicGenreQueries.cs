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

/// <summary>The music genre reads behind the music genre routes. The covers are added elsewhere.</summary>
public sealed class MusicGenreQueries(IDbContextFactory<MediaContext> contextFactory)
{
    private static readonly string[] Letters =
    [
        "*",
        "#",
        "'",
        "\"",
        "1",
        "2",
        "3",
        "4",
        "5",
        "6",
        "7",
        "8",
        "9",
        "0",
    ];

    public async Task<List<MusicGenre>> GetMusicGenresAsync(
        Guid userId,
        CancellationToken ct = default
    )
    {
        await using MediaContext context = await contextFactory.CreateDbContextAsync(ct);
        return await context
            .MusicGenres.AsNoTracking()
            .Where(genre =>
                genre.AlbumMusicGenres.Any(g =>
                    g.Album.Library.LibraryUsers.Any(u => u.UserId == userId)
                )
                || genre.ArtistMusicGenres.Any(g =>
                    g.Artist.Library.LibraryUsers.Any(u => u.UserId == userId)
                )
            )
            .Where(genre =>
                genre.MusicGenreTracks.AsQueryable().Any(TrackAvailability.GenreTrackIsPlayable)
            )
            .Include(genre =>
                genre.MusicGenreTracks.AsQueryable().Where(TrackAvailability.GenreTrackIsPlayable)
            )
            .OrderBy(genre => genre.Name)
            .ThenBy(genre => genre.Id)
            .ToListAsync(ct);
    }

    public async Task<List<MusicGenreCardRow>> GetMusicGenreCardRowsAsync(
        Guid userId,
        CancellationToken ct = default
    )
    {
        await using MediaContext context = await contextFactory.CreateDbContextAsync(ct);
        return await context
            .MusicGenres.AsNoTracking()
            .Where(genre =>
                genre.AlbumMusicGenres.Any(g =>
                    g.Album.Library.LibraryUsers.Any(u => u.UserId == userId)
                )
                || genre.ArtistMusicGenres.Any(g =>
                    g.Artist.Library.LibraryUsers.Any(u => u.UserId == userId)
                )
            )
            .Where(genre =>
                genre.MusicGenreTracks.AsQueryable().Any(TrackAvailability.GenreTrackIsPlayable)
            )
            .OrderBy(genre => genre.Name)
            .ThenBy(genre => genre.Id)
            .Select(genre => new MusicGenreCardRow
            {
                Id = genre.Id,
                Name = genre.Name,
                TrackCount = genre
                    .MusicGenreTracks.AsQueryable()
                    .Count(TrackAvailability.GenreTrackIsPlayable),
            })
            .ToListAsync(ct);
    }

    public async Task<List<MusicGenre>> GetPaginatedMusicGenresAsync(
        Guid userId,
        string letter,
        int take,
        int page,
        CancellationToken ct = default
    )
    {
        await using MediaContext context = await contextFactory.CreateDbContextAsync(ct);
        return await context
            .MusicGenres.AsNoTracking()
            .Where(genre =>
                genre.AlbumMusicGenres.Any(g =>
                    g.Album.Library.LibraryUsers.Any(u => u.UserId == userId)
                )
                || genre.ArtistMusicGenres.Any(g =>
                    g.Artist.Library.LibraryUsers.Any(u => u.UserId == userId)
                )
            )
            .Where(genre =>
                genre.MusicGenreTracks.AsQueryable().Any(TrackAvailability.GenreTrackIsPlayable)
            )
            .Where(genre =>
                (letter == "_" || letter == "#")
                    ? Letters.Any(p => genre.Name.StartsWith(p.ToLower()))
                    : genre.Name.StartsWith(letter.ToLower())
            )
            .Include(genre =>
                genre.MusicGenreTracks.AsQueryable().Where(TrackAvailability.GenreTrackIsPlayable)
            )
            .OrderBy(genre => genre.Name)
            .ThenBy(genre => genre.Id)
            .Skip(page * take)
            .Take(take)
            .ToListAsync(ct);
    }

    public async Task<List<MusicGenreCardRow>> GetPaginatedMusicGenreCardRowsAsync(
        Guid userId,
        string letter,
        int take,
        int page,
        CancellationToken ct = default
    )
    {
        await using MediaContext context = await contextFactory.CreateDbContextAsync(ct);
        return await context
            .MusicGenres.AsNoTracking()
            .Where(genre =>
                genre.AlbumMusicGenres.Any(g =>
                    g.Album.Library.LibraryUsers.Any(u => u.UserId == userId)
                )
                || genre.ArtistMusicGenres.Any(g =>
                    g.Artist.Library.LibraryUsers.Any(u => u.UserId == userId)
                )
            )
            .Where(genre =>
                genre.MusicGenreTracks.AsQueryable().Any(TrackAvailability.GenreTrackIsPlayable)
            )
            .Where(genre =>
                (letter == "_" || letter == "#")
                    ? Letters.Any(p => genre.Name.StartsWith(p.ToLower()))
                    : genre.Name.StartsWith(letter.ToLower())
            )
            .OrderBy(genre => genre.Name)
            .ThenBy(genre => genre.Id)
            .Skip(page * take)
            .Take(take)
            .Select(genre => new MusicGenreCardRow
            {
                Id = genre.Id,
                Name = genre.Name,
                TrackCount = genre
                    .MusicGenreTracks.AsQueryable()
                    .Count(TrackAvailability.GenreTrackIsPlayable),
            })
            .ToListAsync(ct);
    }

    public async Task<MusicGenre?> GetMusicGenreAsync(
        Guid userId,
        Guid genreId,
        CancellationToken ct = default
    )
    {
        await using MediaContext context = await contextFactory.CreateDbContextAsync(ct);
        return await context
            .MusicGenres.AsNoTracking()
            .Where(genre =>
                genre.AlbumMusicGenres.Any(g =>
                    g.Album.Library.LibraryUsers.Any(u => u.UserId == userId)
                )
                || genre.ArtistMusicGenres.Any(g =>
                    g.Artist.Library.LibraryUsers.Any(u => u.UserId == userId)
                )
            )
            .Where(genre => genre.Id == genreId)
            .Where(genre =>
                genre.MusicGenreTracks.AsQueryable().Any(TrackAvailability.GenreTrackIsPlayable)
            )
            .Include(genre =>
                genre.MusicGenreTracks.AsQueryable().Where(TrackAvailability.GenreTrackIsPlayable)
            )
                .ThenInclude(mgt => mgt.Track)
                    .ThenInclude(track => track.TrackUser.Where(tu => tu.UserId == userId))
            .Include(genre =>
                genre.MusicGenreTracks.AsQueryable().Where(TrackAvailability.GenreTrackIsPlayable)
            )
                .ThenInclude(mgt => mgt.Track)
                    .ThenInclude(track => track.ArtistTrack)
                        .ThenInclude(at => at.Artist)
                            .ThenInclude(artist => artist.Translations)
            .Include(genre =>
                genre.MusicGenreTracks.AsQueryable().Where(TrackAvailability.GenreTrackIsPlayable)
            )
                .ThenInclude(mgt => mgt.Track)
                    .ThenInclude(track => track.ArtistTrack)
                        .ThenInclude(at => at.Artist)
                            .ThenInclude(artist => artist.Images)
            .Include(genre =>
                genre.MusicGenreTracks.AsQueryable().Where(TrackAvailability.GenreTrackIsPlayable)
            )
                .ThenInclude(mgt => mgt.Track)
                    .ThenInclude(track => track.AlbumTrack)
                        .ThenInclude(at => at.Album)
                            .ThenInclude(album => album.Translations)
            .Include(genre =>
                genre.MusicGenreTracks.AsQueryable().Where(TrackAvailability.GenreTrackIsPlayable)
            )
                .ThenInclude(mgt => mgt.Track)
                    .ThenInclude(track => track.AlbumTrack)
                        .ThenInclude(at => at.Album)
                            .ThenInclude(album => album.AlbumArtist)
                                .ThenInclude(aa => aa.Artist)
                                    .ThenInclude(artist => artist.Images)
            .FirstOrDefaultAsync(ct);
    }
}
