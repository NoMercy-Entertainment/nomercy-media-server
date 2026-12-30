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

namespace NoMercy.Database.Queries.Jobs;

public static class EncoderCountQueries
{
    public static Task<List<TRow>> QueuedTracksAsync<TRow>(
        QueueContext context,
        CancellationToken cancellationToken
    )
        where TRow : class =>
        context
            .Database.SqlQueryRaw<TRow>(
                """
                SELECT json_extract(Payload, '$.releaseId') AS ReleaseId,
                       COUNT(*) AS Remaining
                FROM QueueJobs
                WHERE Queue = 'encoder-cpu'
                  AND Payload LIKE '%MusicEncodeJob%'
                GROUP BY json_extract(Payload, '$.releaseId')
                """
            )
            .ToListAsync(cancellationToken);

    public static Task<List<TRow>> QueueCountsAsync<TRow>(
        QueueContext context,
        CancellationToken cancellationToken
    )
        where TRow : class =>
        context
            .Database.SqlQueryRaw<TRow>(
                """
                SELECT CASE
                         WHEN Payload LIKE '%VideoEncodeJob%' THEN 'video'
                         WHEN Payload LIKE '%MusicEncodeJob%' THEN 'music'
                         ELSE 'maintenance'
                       END AS Kind,
                       SUM(CASE WHEN ReservedAt IS NULL THEN 1 ELSE 0 END) AS Pending,
                       SUM(CASE WHEN ReservedAt IS NULL THEN 0 ELSE 1 END) AS Running
                FROM QueueJobs
                WHERE Queue = 'encoder'
                   OR (Queue = 'encoder-cpu' AND Payload LIKE '%MusicEncodeJob%')
                GROUP BY Kind
                """
            )
            .ToListAsync(cancellationToken);
}
