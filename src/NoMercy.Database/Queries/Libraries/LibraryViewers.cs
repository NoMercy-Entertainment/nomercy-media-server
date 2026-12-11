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

namespace NoMercy.Database.Queries.Libraries;

/// <summary>Who may see a library: the users it is shared with, the same rule the title lists filter on.</summary>
public sealed class LibraryViewers(IDbContextFactory<MediaContext> contextFactory)
{
    public async Task<List<Guid>> Of(Ulid libraryId, CancellationToken ct)
    {
        await using MediaContext context = await contextFactory.CreateDbContextAsync(ct);

        return await context
            .LibraryUser.AsNoTracking()
            .Where(share => share.LibraryId == libraryId)
            .Select(share => share.UserId)
            .ToListAsync(ct);
    }
}
