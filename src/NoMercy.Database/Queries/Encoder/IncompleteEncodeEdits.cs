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
using NoMercy.Database.Models.Encoder;

namespace NoMercy.Database.Queries.Encoder;

/// <summary>Removes encodes from the quarantine list.</summary>
public sealed class IncompleteEncodeEdits(IDbContextFactory<MediaContext> contextFactory)
{
    public async Task RemoveAsync(IncompleteEncode row)
    {
        await using MediaContext context = await contextFactory.CreateDbContextAsync();

        context.IncompleteEncodes.Remove(row);
        await context.SaveChangesAsync();
    }

    public async Task<int> RemoveAllAsync()
    {
        await using MediaContext context = await contextFactory.CreateDbContextAsync();

        return await context.IncompleteEncodes.ExecuteDeleteAsync();
    }
}
