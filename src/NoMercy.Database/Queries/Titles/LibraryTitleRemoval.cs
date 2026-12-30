// -----------------------------------------------------------------------------
//  Copyright (c) 2024-present NoMercy Entertainment. All rights reserved.
//
//  This file is part of NoMercy MediaServer, source-available software (NOT open
//  source). Personal use and contributions are welcome; distribution, resale,
//  relicensing, and commercial exploitation are prohibited without explicit
//  written consent. See LICENSE for full terms. Distributed WITHOUT ANY WARRANTY.
//  SPDX-License-Identifier: LicenseRef-NoMercy-Proprietary
// -----------------------------------------------------------------------------

using Microsoft.EntityFrameworkCore;

namespace NoMercy.Database.Queries.Titles;

public static class LibraryTitleRemoval
{
    public static Task<IReadOnlyList<RemovedTitle>> MovieAsync(
        IDbContextFactory<MediaContext> contextFactory,
        int id,
        CancellationToken ct
    ) =>
        RemovedTitle.DeleteAsync(
            contextFactory,
            c => c.Movies,
            id,
            MediaSubtreeDelete.MovieAsync,
            ct
        );

    public static Task<IReadOnlyList<RemovedTitle>> CollectionAsync(
        IDbContextFactory<MediaContext> contextFactory,
        int id,
        CancellationToken ct
    ) =>
        RemovedTitle.DeleteAsync(
            contextFactory,
            context =>
                context
                    .CollectionLibrary.Where(row => row.CollectionId == id)
                    .Select(row => new RemovedTitle(row.Collection.Title, row.LibraryId)),
            id,
            MediaSubtreeDelete.CollectionAsync,
            ct
        );

    public static Task<IReadOnlyList<RemovedTitle>> ShowAsync(
        IDbContextFactory<MediaContext> contextFactory,
        int id,
        CancellationToken ct
    ) => RemovedTitle.DeleteAsync(contextFactory, c => c.Tvs, id, MediaSubtreeDelete.ShowAsync, ct);
}
