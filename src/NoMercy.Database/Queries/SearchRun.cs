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
using NoMercy.NmSystem.Extensions;

namespace NoMercy.Database.Queries;

/// <summary>What every search starts with: the normalized query, and no rows for an empty one.</summary>
public static class SearchRun
{
    public static async Task<List<T>> Of<T>(
        IDbContextFactory<MediaContext> contextFactory,
        string query,
        Func<MediaContext, string, Task<List<T>>> find,
        CancellationToken ct
    )
    {
        string needle = query.NormalizeSearch();
        if (needle.Length == 0)
            return [];

        await using MediaContext context = await contextFactory.CreateDbContextAsync(ct);

        return await find(context, needle);
    }
}
