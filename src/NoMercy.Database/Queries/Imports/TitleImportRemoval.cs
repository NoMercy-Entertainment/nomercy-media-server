// -----------------------------------------------------------------------------
//  Copyright (c) 2024-present NoMercy Entertainment. All rights reserved.
//
//  This file is part of NoMercy MediaServer, source-available software (NOT open
//  source). Personal use and contributions are welcome; distribution, resale,
//  relicensing, and commercial exploitation are prohibited without explicit
//  written consent. See LICENSE for full terms. Distributed WITHOUT ANY WARRANTY.
//  SPDX-License-Identifier: LicenseRef-NoMercy-Proprietary
// -----------------------------------------------------------------------------

using System.Data;
using Microsoft.EntityFrameworkCore;

namespace NoMercy.Database.Queries.Imports;

public static class TitleImportRemoval
{
    public static Task RemoveShowAsync(MediaContext context, int id) =>
        RemoveAsync(context, () => context.Tvs.Where(show => show.Id == id).ExecuteDeleteAsync());

    public static Task RemoveMovieAsync(MediaContext context, int id) =>
        RemoveAsync(context, () =>
            context.Movies.Where(movie => movie.Id == id).ExecuteDeleteAsync()
        );

    public static Task RemoveCollectionAsync(MediaContext context, int id) =>
        RemoveAsync(context, () =>
            context.Collections.Where(collection => collection.Id == id).ExecuteDeleteAsync()
        );

    private static async Task RemoveAsync(MediaContext context, Func<Task<int>> delete)
    {
        // The global Restrict policy needs a pinned connection for the delete.
        bool ownsConnection = context.Database.GetDbConnection().State != ConnectionState.Open;
        if (ownsConnection)
            await context.Database.OpenConnectionAsync();

        try
        {
            await context.Database.ExecuteSqlRawAsync("PRAGMA foreign_keys = OFF");
            try
            {
                await delete();
            }
            finally
            {
                await context.Database.ExecuteSqlRawAsync("PRAGMA foreign_keys = ON");
            }
        }
        finally
        {
            if (ownsConnection)
                await context.Database.CloseConnectionAsync();
        }
    }
}
