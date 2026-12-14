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
using NoMercy.Database.Models.Movies;
using NoMercy.Database.Queries.Overview;
using NoMercy.Database.Queries.People;

namespace NoMercy.Database.Queries.Titles;

/// <summary>
/// The blocks of one collection page. Every read is empty for a collection in a library the user
/// cannot see: today's GET /collection/{id} sends them to anyone who asks.
/// </summary>
public sealed class CollectionInfoQueries(IDbContextFactory<MediaContext> contextFactory)
{
    /// <summary>The card of the collection itself, or null when the user cannot see it.</summary>
    public async Task<OverviewCardRow?> Card(
        Guid userId,
        int id,
        string? language,
        CancellationToken ct
    )
    {
        await using MediaContext context = await contextFactory.CreateDbContextAsync(ct);

        return await context
            .Collections.VisibleTo(userId)
            .Where(collection => collection.Id == id)
            .AsCards(language)
            .AsNoTracking()
            .FirstOrDefaultAsync(ct);
    }

    /// <summary>Whether the user likes the collection, and whether it is on the watch list.</summary>
    public async Task<(bool Liked, bool OnWatchList)> Marks(
        Guid userId,
        int id,
        CancellationToken ct
    )
    {
        await using MediaContext context = await contextFactory.CreateDbContextAsync(ct);

        return (
            await context
                .Set<CollectionUser>()
                .AnyAsync(row => row.CollectionId == id && row.UserId == userId, ct),
            await context
                .WatchListItems.Where(item => item.CollectionId == id)
                .AnyAsync(item => item.UserId == userId, ct)
        );
    }

    /// <summary>The people who act in the movies of the collection, by role order, each once.</summary>
    public Task<List<PersonRow>> Cast(Guid userId, int id, CancellationToken ct) =>
        Seen(
            userId,
            id,
            (context, movies) =>
                TitleInfoQueries.PeopleOf(
                    context
                        .Casts.Where(cast => movies.Contains(cast.MovieId))
                        .OrderBy(cast => cast.Role.Order)
                        .ThenBy(cast => cast.Id)
                        .Select(cast => cast.Person),
                    ct
                ),
            ct
        );

    /// <summary>The people who made the movies of the collection, by job order, each once.</summary>
    public Task<List<PersonRow>> Crew(Guid userId, int id, CancellationToken ct) =>
        Seen(
            userId,
            id,
            (context, movies) =>
                TitleInfoQueries.PeopleOf(
                    context
                        .Crews.Where(crew => movies.Contains(crew.MovieId))
                        .OrderBy(crew => crew.Job.Order)
                        .ThenBy(crew => crew.Id)
                        .Select(crew => crew.Person),
                    ct
                ),
            ct
        );

    private async Task<List<PersonRow>> Seen(
        Guid userId,
        int id,
        Func<MediaContext, List<int?>, Task<List<PersonRow>>> read,
        CancellationToken ct
    )
    {
        await using MediaContext context = await contextFactory.CreateDbContextAsync(ct);

        if (!await context.Collections.VisibleTo(userId).AnyAsync(row => row.Id == id, ct))
            return [];

        List<int?> movies = await context
            .Set<CollectionMovie>()
            .Where(link => link.CollectionId == id)
            .Select(link => (int?)link.MovieId)
            .ToListAsync(ct);

        return await read(context, movies);
    }
}
