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

public static class EncodeTaskOutcomeQueries
{
    public static Task<EncodeTaskOutcome?> FirstOutcomeOfKindAsync(
        this MediaContext context,
        string groupTag,
        string kind,
        CancellationToken ct = default
    ) =>
        OutcomesForGroup(context, groupTag)
            .FirstOrDefaultAsync(outcome => outcome.Kind == kind, ct);

    public static Task<List<EncodeTaskOutcome>> OutcomesForTasksAsync(
        this MediaContext context,
        string groupTag,
        IReadOnlyList<string> taskIds,
        CancellationToken ct = default
    ) =>
        OutcomesForGroup(context, groupTag)
            .Where(outcome => taskIds.Contains(outcome.TaskId))
            .ToListAsync(ct);

    public static Task<List<EncodeTaskOutcome>> OutcomesForGroupAsync(
        this MediaContext context,
        string groupTag,
        CancellationToken ct = default
    ) => OutcomesForGroup(context, groupTag).ToListAsync(ct);

    private static IQueryable<EncodeTaskOutcome> OutcomesForGroup(
        MediaContext context,
        string groupTag
    ) => context.EncodeTaskOutcomes.AsNoTracking().Where(outcome => outcome.GroupTag == groupTag);
}
