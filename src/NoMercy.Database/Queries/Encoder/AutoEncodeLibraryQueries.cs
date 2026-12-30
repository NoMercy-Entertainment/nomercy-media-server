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

namespace NoMercy.Database.Queries.Encoder;

public static class AutoEncodeLibraryQueries
{
    public static Task<List<Folder>> ListPresetFoldersAsync(
        MediaContext context,
        Ulid libraryId,
        CancellationToken ct
    ) =>
        context
            .Folders.Include(folder => folder.EncodingPresetFolders)
                .ThenInclude(link => link.Preset)
            .Include(folder => folder.FolderLibraries)
            .Where(folder =>
                folder.FolderLibraries.Any(link => link.LibraryId == libraryId)
                && folder.EncodingPresetFolders.Any()
            )
            .ToListAsync(ct);

    public static Task<Dictionary<Ulid, string>> ListDriverTypesAsync(
        MediaContext context,
        CancellationToken ct
    ) =>
        context
            .Drivers.AsNoTracking()
            .ToDictionaryAsync(driver => driver.Id, driver => driver.Type, ct);
}
