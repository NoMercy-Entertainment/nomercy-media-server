// -----------------------------------------------------------------------------
//  Copyright (c) 2024-present NoMercy Entertainment. All rights reserved.
//
//  This file is part of NoMercy MediaServer, source-available software (NOT open
//  source). Personal use and contributions are welcome; distribution, resale,
//  relicensing, and commercial exploitation are prohibited without explicit
//  written consent. See LICENSE for full terms. Distributed WITHOUT ANY WARRANTY.
//  SPDX-License-Identifier: LicenseRef-NoMercy-Proprietary
// -----------------------------------------------------------------------------

using System.Runtime.CompilerServices;
using Microsoft.EntityFrameworkCore;
using NoMercy.Database.Models.Movies;

namespace NoMercy.Database.Queries.Imports;

public static class WatchProviderImportEdits
{
    private const string OwnerColumn = "OWNER_COLUMN";
    private const string InsertSql = """
        INSERT INTO WatchProviderMedia
            (Id, WatchProviderId, CountryCode, ProviderType, OWNER_COLUMN, Link)
        VALUES
            ({0}, {1}, {2}, {3}, {4}, {5})
        ON CONFLICT DO UPDATE SET Link = excluded.Link
        """;

    public static Task StoreShowLinksAsync(MediaContext context, List<WatchProviderMedia> rows) =>
        StoreLinksAsync(context, rows, nameof(WatchProviderMedia.TvId), row => row.TvId);

    public static Task StoreMovieLinksAsync(MediaContext context, List<WatchProviderMedia> rows) =>
        StoreLinksAsync(context, rows, nameof(WatchProviderMedia.MovieId), row => row.MovieId);

    private static async Task StoreLinksAsync(
        MediaContext context,
        List<WatchProviderMedia> rows,
        string ownerColumn,
        Func<WatchProviderMedia, int?> ownerId
    )
    {
        string format = InsertSql.Replace(OwnerColumn, ownerColumn, StringComparison.Ordinal);
        foreach (WatchProviderMedia row in rows)
            await context.Database.ExecuteSqlAsync(
                FormattableStringFactory.Create(
                    format,
                    row.Id.ToString(),
                    row.WatchProviderId,
                    row.CountryCode,
                    row.ProviderType,
                    ownerId(row),
                    row.Link
                )
            );
    }
}
