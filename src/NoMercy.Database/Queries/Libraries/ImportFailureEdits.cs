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

namespace NoMercy.Database.Queries.Libraries;

public static class ImportFailureEdits
{
    public static async Task RecordAsync(
        MediaContext context,
        (string JobType, string FilePath) key,
        (Ulid? LibraryId, string ErrorMessage) details,
        CancellationToken ct = default
    )
    {
        ImportFailure? existing = await context.ImportFailures.FirstOrDefaultAsync(
            row => row.JobType == key.JobType && row.FilePath == key.FilePath && !row.Resolved,
            ct
        );
        if (existing is null)
        {
            existing = new() { JobType = key.JobType, FilePath = key.FilePath };
            ApplyDetails(existing, details);
            context.ImportFailures.Add(existing);
        }
        else
        {
            existing.RetryCount += 1;
            ApplyDetails(existing, details);
        }

        await context.SaveChangesAsync(ct);
    }

    private static void ApplyDetails(
        ImportFailure failure,
        (Ulid? LibraryId, string ErrorMessage) details
    )
    {
        failure.LastAttemptAt = DateTimeOffset.UtcNow;
        failure.LibraryId = details.LibraryId;
        failure.ErrorMessage = details.ErrorMessage;
    }
}
