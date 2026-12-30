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
using NoMercy.Database.Models.Encoder;

namespace NoMercy.Database.Queries.Encoder;

public static class EncodeTaskOutcomeEdits
{
    public static async Task RecordTaskOutcomesAsync(
        this MediaContext context,
        IEnumerable<string> taskIds,
        Func<string, EncodeTaskOutcome> createOutcome,
        CancellationToken ct = default
    )
    {
        foreach (string taskId in taskIds)
        {
            EncodeTaskOutcome? existing = await context.EncodeTaskOutcomes.FirstOrDefaultAsync(
                outcome => outcome.TaskId == taskId,
                ct
            );
            EncodeTaskOutcome completed = createOutcome(taskId);
            if (existing is null)
                context.EncodeTaskOutcomes.Add(completed);
            else
                UpdateOutcome(existing, completed);
        }

        await context.SaveChangesAsync(ct);
    }

    private static void UpdateOutcome(EncodeTaskOutcome existing, EncodeTaskOutcome outcome)
    {
        existing.Success = outcome.Success;
        existing.ErrorMessage = outcome.ErrorMessage;
        existing.OutputArtifactsJson = outcome.OutputArtifactsJson;
        existing.CompletedAt = outcome.CompletedAt;
    }
}
