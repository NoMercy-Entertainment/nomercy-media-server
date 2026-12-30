// -----------------------------------------------------------------------------
//  Copyright (c) 2024-present NoMercy Entertainment. All rights reserved.
//
//  This file is part of NoMercy MediaServer, source-available software (NOT open
//  source). Personal use and contributions are welcome; distribution, resale,
//  relicensing, and commercial exploitation are prohibited without explicit
//  written consent. See LICENSE for full terms. Distributed WITHOUT ANY WARRANTY.
//  SPDX-License-Identifier: LicenseRef-NoMercy-Proprietary
// -----------------------------------------------------------------------------

using NoMercy.Database;
using NoMercy.Database.Queries.Settings;
using NoMercyQueue;

namespace NoMercy.Service.Workers;

internal static class MusicRepairDispatch
{
    internal static async Task OnceAsync(
        string key,
        Action<QueueRunner> dispatch,
        Action log,
        CancellationToken ct
    )
    {
        if (QueueRunner.Current is null)
            return;
        await using AppDbContext context = new();
        NoMercy.Database.Models.Common.Configuration? flag = await SeedSettings.FindAsync(
            context,
            key,
            ct
        );
        if (SeedSettings.IsDone(flag))
            return;
        dispatch(QueueRunner.Current);
        await SeedSettings.MarkDoneAsync(context, flag, key, ct);
        log();
    }
}
