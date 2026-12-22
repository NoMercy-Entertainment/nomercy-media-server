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
    public async Task<List<MusicGenre>> GetMusicGenresAsync(
        Guid userId,
        CancellationToken ct = default
    )
    {
        await using MediaContext context = await contextFactory.CreateDbContextAsync(ct);
        return await PlayableGenres(context, userId)
            .IncludePlayableTracks()
            .OrderedByName()
            .ToListAsync(ct);
    }

    public async Task<List<MusicGenreCardRow>> GetMusicGenreCardRowsAsync(
        Guid userId,
        CancellationToken ct = default
    )
    {
        await using MediaContext context = await contextFactory.CreateDbContextAsync(ct);
        return await PlayableGenres(context, userId)
            .OrderedByName()
            .SelectCardRows()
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
        return await PlayableGenres(context, userId)
            .StartingWithLetter(letter)
            .IncludePlayableTracks()
            .OrderedByName()
            .Page(take, page)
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
        return await PlayableGenres(context, userId)
            .StartingWithLetter(letter)
            .OrderedByName()
            .Page(take, page)
            .SelectCardRows()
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
            .InLibrariesOfUser(userId)
            .Where(genre => genre.Id == genreId)
            .WithPlayableTracksOnly()
            .IncludeTrackUserData(userId)
            .IncludeTrackArtistTranslations()
            .IncludeTrackArtistImages()
            .IncludeTrackAlbumTranslations()
            .IncludeTrackAlbumArtistImages()
            .FirstOrDefaultAsync(ct);
    }

    private static IQueryable<MusicGenre> PlayableGenres(MediaContext context, Guid userId) =>
        context.MusicGenres.AsNoTracking().InLibrariesOfUser(userId).WithPlayableTracksOnly();
}
