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
using NoMercy.Database;

namespace NoMercy.Database.Queries.Titles;

/// <summary>What a delete removed from one library: the title and that library.</summary>
public sealed record RemovedTitle(string Title, Ulid LibraryId)
{
    /// <summary>Reads a title row with its own LibraryId, then runs the delete.</summary>
    public static Task<IReadOnlyList<RemovedTitle>> DeleteAsync<T>(
        IDbContextFactory<MediaContext> contextFactory,
        Func<MediaContext, IQueryable<T>> titles,
        int id,
        Func<MediaContext, int, CancellationToken, Task> delete,
        CancellationToken ct
    )
        where T : class =>
        DeleteAsync(
            contextFactory,
            context =>
                titles(context)
                    .Where(row => EF.Property<int>(row, "Id") == id)
                    .Select(row => new RemovedTitle(
                        EF.Property<string>(row, "Title"),
                        EF.Property<Ulid>(row, "LibraryId")
                    )),
            id,
            delete,
            ct
        );

    /// <summary>Reads what the delete will remove, one row per library, then runs the delete.</summary>
    public static async Task<IReadOnlyList<RemovedTitle>> DeleteAsync(
        IDbContextFactory<MediaContext> contextFactory,
        Func<MediaContext, IQueryable<RemovedTitle>> removed,
        int id,
        Func<MediaContext, int, CancellationToken, Task> delete,
        CancellationToken ct
    )
    {
        await using MediaContext context = await contextFactory.CreateDbContextAsync(ct);
        List<RemovedTitle> rows = await removed(context).AsNoTracking().ToListAsync(ct);
        await delete(context, id, ct);
        return rows;
    }
}
