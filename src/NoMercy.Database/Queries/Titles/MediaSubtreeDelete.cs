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

namespace NoMercy.Database.Queries.Titles;

/// <summary>
/// Removing a title is one DELETE of its row: every table under it cascades in the
/// database, with foreign key enforcement on, in one statement.
/// </summary>
public static class MediaSubtreeDelete
{
    public static Task ShowAsync(MediaContext context, int id, CancellationToken ct = default) =>
        context.Tvs.Where(tv => tv.Id == id).ExecuteDeleteAsync(ct);

    public static Task MovieAsync(MediaContext context, int id, CancellationToken ct = default) =>
        context.Movies.Where(movie => movie.Id == id).ExecuteDeleteAsync(ct);

    public static Task CollectionAsync(
        MediaContext context,
        int id,
        CancellationToken ct = default
    ) => context.Collections.Where(collection => collection.Id == id).ExecuteDeleteAsync(ct);
}
