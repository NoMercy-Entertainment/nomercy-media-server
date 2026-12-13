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

namespace NoMercy.Data.Repositories;

/// <summary>What a delete removed: the title and the library it was in.</summary>
public sealed record RemovedTitle(string Title, Ulid LibraryId)
{
    /// <summary>Reads the title row, then runs the delete; null when the row was not there.</summary>
    internal static async Task<RemovedTitle?> DeleteAsync<T>(
        IDbContextFactory<MediaContext> contextFactory,
        Func<MediaContext, IQueryable<T>> titles,
        int id,
        Func<MediaContext, int, CancellationToken, Task> delete,
        CancellationToken ct
    )
        where T : class
    {
        await using MediaContext context = await contextFactory.CreateDbContextAsync(ct);
        RemovedTitle? removed = await titles(context)
            .AsNoTracking()
            .Where(row => EF.Property<int>(row, "Id") == id)
            .Select(row => new RemovedTitle(EF.Property<string>(row, "Title"), EF.Property<Ulid>(row, "LibraryId")))
            .FirstOrDefaultAsync(ct);
        await delete(context, id, ct);
        return removed;
    }
}
