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

/// <summary>Records and removes quarantined encodes.</summary>
public sealed class IncompleteEncodeEdits(IDbContextFactory<MediaContext> contextFactory)
{
    public static async Task RecordAsync(
        MediaContext context,
        IncompleteEncode attempt,
        CancellationToken ct
    )
    {
        IncompleteEncode? existing = await IncompleteEncodeQueries
            .ForMedia(context, attempt.MediaId, attempt.FolderId)
            .FirstOrDefaultAsync(ct);
        if (existing is null)
        {
            attempt.FirstSeenAt = attempt.LastSeenAt = DateTime.UtcNow;
            context.IncompleteEncodes.Add(attempt);
        }
        else
        {
            existing.MissingRenditions = attempt.MissingRenditions;
            existing.LastError = attempt.LastError;
            existing.AttemptsMade = attempt.AttemptsMade;
            existing.LastSeenAt = DateTime.UtcNow;
        }

        await context.SaveChangesAsync(ct);
    }

    public static Task<int> RemoveForMediaAsync(
        MediaContext context,
        long mediaId,
        string folderId,
        CancellationToken ct
    ) => IncompleteEncodeQueries.ForMedia(context, mediaId, folderId).ExecuteDeleteAsync(ct);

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
