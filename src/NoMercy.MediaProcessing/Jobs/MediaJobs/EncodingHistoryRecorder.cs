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
using Microsoft.Extensions.Logging;
using NoMercy.Database;
using NoMercy.Database.Models.Media;

namespace NoMercy.MediaProcessing.Jobs.MediaJobs;

/// <summary>
/// Appends one dashboard-facing <see cref="EncodingHistory"/> row. History is best-effort:
/// a failed write never turns a completed encode into a failed job, but it is always
/// reported at Warning with the job id so a dashboard that reads zero rows has a cause.
/// </summary>
internal static class EncodingHistoryRecorder
{
    internal static async Task<bool> TryRecordAsync(
        MediaContext context,
        EncodingHistory entry,
        string jobId,
        ILogger log
    )
    {
        try
        {
            context.EncodingHistory.Add(entry);
            await context.SaveChangesAsync();
            return true;
        }
        catch (Exception ex)
        {
            log.LogWarning(
                ex,
                "Could not record encoding history for job {JobId} ({InputPath})",
                jobId,
                entry.InputPath
            );

            // A row left Added would be saved again, and fail again, by the context's next save.
            try
            {
                context.Entry(entry).State = EntityState.Detached;
            }
            catch (Exception detachError)
            {
                log.LogDebug(
                    detachError,
                    "Could not detach the failed history row of job {JobId}",
                    jobId
                );
            }

            return false;
        }
    }
}
