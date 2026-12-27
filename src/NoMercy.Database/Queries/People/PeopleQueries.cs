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
using NoMercy.Database.Viewers;

namespace NoMercy.Database.Queries.People;

/// <summary>One person as their card shows them; <paramref name="Credit"/> is their character or job in a cast or crew row.</summary>
public sealed record PersonRow(
    int Id,
    string Name,
    string? Profile,
    string? ColorPalette,
    bool HasDied = false,
    string? Credit = null,
    int? Order = null
);

/// <summary>The people with a cast credit in a title the user sees.</summary>
public sealed class PeopleQueries(ViewerContexts contexts)
{
    /// <summary>The people by popularity, most popular first. A guest of one episode is not listed, as today.</summary>
    public async Task<List<PersonRow>> Listed(CancellationToken ct)
    {
        await using MediaContext context = await contexts.Open(ct);

        return await context
            .People.Where(person => person.Casts.Any(cast => cast.EpisodeId == null))
            .OrderByDescending(person => person.Popularity)
            .ThenBy(person => person.Id)
            .AsCards()
            .AsNoTracking()
            .ToListAsync(ct);
    }
}
