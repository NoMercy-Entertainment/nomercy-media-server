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
using NoMercy.Database.Models.Storage;

namespace NoMercy.Database.Queries.Storage;

public static class StorageDriverQueries
{
    public static Driver? Find(MediaContext context, Ulid driverId) =>
        context.Drivers.AsNoTracking().FirstOrDefault(d => d.Id == driverId);

    public static Task<List<Folder>> FoldersAsync(MediaContext context, CancellationToken ct) =>
        context.Folders.AsNoTracking().Include(folder => folder.Driver).ToListAsync(ct);

    public static Task<Folder?> FolderAsync(
        MediaContext context,
        Ulid folderId,
        CancellationToken ct
    ) =>
        context
            .Folders.AsNoTracking()
            .Include(item => item.Driver)
            .FirstOrDefaultAsync(item => item.Id == folderId, ct);
}
