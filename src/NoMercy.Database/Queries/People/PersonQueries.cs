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
using NoMercy.Database.Models.People;

namespace NoMercy.Database.Queries.People;

/// <summary>People as entities: a page of the people a user can reach, and one person with their credits.</summary>
public sealed class PersonQueries(IDbContextFactory<MediaContext> contextFactory)
{
    public async Task<List<Person>> GetPeopleAsync(
        Guid userId,
        string language,
        int take,
        int page = 0,
        CancellationToken ct = default
    )
    {
        await using MediaContext context = await contextFactory.CreateDbContextAsync(ct);

        return await context
            .People.AsNoTracking()
            .Where(person =>
                person.Casts.Any(cast =>
                    cast.Tv != null
                    && cast.Tv.Library.LibraryUsers.FirstOrDefault(u => u.UserId.Equals(userId))
                        != null
                )
                || person.Casts.Any(cast =>
                    cast.Movie != null
                    && cast.Movie.Library.LibraryUsers.FirstOrDefault(u => u.UserId.Equals(userId))
                        != null
                )
            )
            .Include(person =>
                person.Translations.Where(translation => translation.Iso6391 == language)
            )
            .OrderByDescending(person => person.Popularity)
            .ThenBy(person => person.Id)
            .Skip(page * take)
            .Take(take)
            .ToListAsync(ct);
    }

    public async Task<Person?> GetPersonWithCreditsAsync(int id, CancellationToken ct = default)
    {
        await using MediaContext context = await contextFactory.CreateDbContextAsync(ct);

        return await context
            .People.AsNoTracking()
            .Where(person => person.Id == id)
            .Include(person => person.Casts)
                .ThenInclude(cast => cast.Movie)
                    .ThenInclude(movie => movie!.VideoFiles)
            .Include(person => person.Casts)
                .ThenInclude(cast => cast.Tv)
                    .ThenInclude(tv => tv!.Episodes)
                        .ThenInclude(episode => episode.VideoFiles)
            .Include(person => person.Crews)
                .ThenInclude(crew => crew.Movie)
                    .ThenInclude(movie => movie!.VideoFiles)
            .Include(person => person.Crews)
                .ThenInclude(crew => crew.Tv)
                    .ThenInclude(tv => tv!.Episodes)
                        .ThenInclude(episode => episode.VideoFiles)
            .FirstOrDefaultAsync(ct);
    }
}
