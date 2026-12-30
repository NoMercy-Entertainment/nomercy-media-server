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
using NoMercy.Database.Models.Libraries;

namespace NoMercy.Database.Queries.Libraries;

public static class LibraryScanQueries
{
    public static Task<List<Ulid>> IdsAsync(MediaContext context, CancellationToken ct) =>
        context.Libraries.AsNoTracking().Select(library => library.Id).ToListAsync(ct);

    public static Task<List<(Ulid Id, int Interval)>> RefreshIntervalsAsync(
        MediaContext context,
        CancellationToken ct
    ) =>
        context
            .Libraries.AsNoTracking()
            .Select(library => new ValueTuple<Ulid, int>(library.Id, library.AutoRefreshInterval))
            .ToListAsync(ct);

    public static Task<Library> RequireTrackedWithFoldersAsync(
        MediaContext context,
        Ulid libraryId,
        CancellationToken ct = default
    ) => TrackedWithFolders(context, libraryId).FirstAsync(ct);

    public static Task<Library?> FindTrackedWithFoldersAsync(
        MediaContext context,
        Ulid libraryId,
        CancellationToken ct = default
    ) => TrackedWithFolders(context, libraryId).FirstOrDefaultAsync(ct);

    private static IQueryable<Library> TrackedWithFolders(MediaContext context, Ulid libraryId) =>
        context
            .Libraries.Where(library => library.Id == libraryId)
            .Include(library => library.FolderLibraries)
                .ThenInclude(link => link.Folder);
}
