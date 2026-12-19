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
using NoMercy.Data.Repositories;
using NoMercy.Database;
using NoMercy.Database.Queries.Titles;
using NoMercy.MediaProcessing.Jobs;

namespace NoMercy.Data.Services;

/// <summary>Removes a movie or a show with everything under it, and says which libraries lost it.</summary>
public sealed class TitleRemoval(IDbContextFactory<MediaContext> contextFactory)
{
    public Task<IReadOnlyList<RemovedTitle>> DeleteMovieAsync(
        int id,
        CancellationToken ct = default
    ) =>
        RemovedTitle.DeleteAsync(
            contextFactory,
            c => c.Movies,
            id,
            MediaSubtreeDelete.MovieAsync,
            ct
        );

    public Task<IReadOnlyList<RemovedTitle>> DeleteCollectionAsync(
        int id,
        CancellationToken ct = default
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

    public Task<IReadOnlyList<RemovedTitle>> DeleteShowAsync(
        int id,
        CancellationToken ct = default
    ) => RemovedTitle.DeleteAsync(contextFactory, c => c.Tvs, id, MediaSubtreeDelete.ShowAsync, ct);
}
