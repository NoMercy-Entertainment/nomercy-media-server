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

using FlexLabs.EntityFrameworkCore.Upsert;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using NoMercy.Database.Models.Movies;
using NoMercy.Database.Models.Users;

namespace NoMercy.Database.Queries.Movies;

/// <summary>The movie writes behind the movie routes: like and watch list.</summary>
public sealed class MovieEdits(
    IDbContextFactory<MediaContext> contextFactory,
    ILogger<MovieEdits> logger
)
{
    public async Task<bool> LikeMovieAsync(
        int id,
        Guid userId,
        bool like,
        CancellationToken ct = default
    )
    {
        try
        {
            await using MediaContext context = await contextFactory.CreateDbContextAsync(ct);
            MovieUser? movieUser = await context.MovieUser.FirstOrDefaultAsync(
                mu => mu.MovieId == id && mu.UserId == userId,
                ct
            );

            if (like)
            {
                await context
                    .MovieUser.Upsert(new(id, userId))
                    .On(m => new { m.MovieId, m.UserId })
                    .WhenMatched(m => new() { MovieId = m.MovieId, UserId = m.UserId })
                    .RunAsync();
            }
            else if (movieUser != null)
            {
                context.MovieUser.Remove(movieUser);
                await context.SaveChangesAsync(ct);
            }

            return true;
        }
        catch (Exception e)
        {
            logger.LogError(e.Message);
            return false;
        }
    }

    public async Task<bool> AddToWatchListAsync(
        int movieId,
        Guid userId,
        bool add = true,
        CancellationToken ct = default
    )
    {
        await using MediaContext context = await contextFactory.CreateDbContextAsync(ct);
        Movie? movie = await context
            .Movies.AsNoTracking()
            .FirstOrDefaultAsync(m => m.Id == movieId, ct);

        if (movie is null)
            return false;

        if (add)
        {
            bool listed = await context.WatchListItems.AnyAsync(
                w => w.UserId == userId && w.MovieId == movieId,
                ct
            );

            if (!listed)
            {
                context.WatchListItems.Add(new() { UserId = userId, MovieId = movieId });
                await context.SaveChangesAsync(ct);
            }
        }
        else
        {
            await context
                .WatchListItems.Where(w => w.UserId == userId && w.MovieId == movieId)
                .ExecuteDeleteAsync(ct);
        }

        return true;
    }
}
