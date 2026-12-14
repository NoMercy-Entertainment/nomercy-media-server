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

namespace NoMercy.Database.Queries.People;

/// <summary>One person of the people list, as the card of that person shows them.</summary>
public sealed record PersonRow(int Id, string Name, string? Profile, string? ColorPalette);

/// <summary>The people with a cast credit in a title the user sees.</summary>
public sealed class PeopleQueries(IDbContextFactory<MediaContext> contextFactory)
{
    /// <summary>The people by popularity, most popular first.</summary>
    public async Task<List<PersonRow>> Listed(Guid userId, CancellationToken ct)
    {
        await using MediaContext context = await contextFactory.CreateDbContextAsync(ct);

        return await context
            .People.Where(person =>
                person.Casts.Any(cast =>
                    (
                        cast.Tv != null
                        && cast.Tv.Library.LibraryUsers.Any(user => user.UserId == userId)
                    )
                    || (
                        cast.Movie != null
                        && cast.Movie.Library.LibraryUsers.Any(user => user.UserId == userId)
                    )
                )
            )
            .OrderByDescending(person => person.Popularity)
            .ThenBy(person => person.Id)
            .Select(person => new PersonRow(
                person.Id,
                person.Name,
                person.Profile,
                person._colorPalette
            ))
            .AsNoTracking()
            .ToListAsync(ct);
    }
}
