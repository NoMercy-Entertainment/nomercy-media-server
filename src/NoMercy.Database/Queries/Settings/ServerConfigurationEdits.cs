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

using FlexLabs.EntityFrameworkCore.Upsert;
using Microsoft.EntityFrameworkCore;
using NoMercy.Database.Queries.Dashboard;
using NoMercy.NmSystem.Information;

namespace NoMercy.Database.Queries.Settings;

/// <summary>Writes server-wide settings in the Configuration table.</summary>
public sealed class ServerConfigurationEdits(IDbContextFactory<AppDbContext> contextFactory)
{
    /// <summary>
    /// Stores <paramref name="value"/> under <paramref name="key"/>. A null
    /// <paramref name="modifiedBy"/> keeps the user who last changed the setting.
    /// </summary>
    public async Task SetValueAsync(
        string key,
        string value,
        Guid? modifiedBy,
        CancellationToken ct = default
    )
    {
        await using AppDbContext context = await contextFactory.CreateDbContextAsync(ct);

        await context
            .Configuration.Upsert(
                new()
                {
                    Key = key,
                    Value = value,
                    ModifiedBy = modifiedBy,
                }
            )
            .On(row => row.Key)
            .WhenMatched(
                (stored, incoming) =>
                    new()
                    {
                        Value = incoming.Value,
                        ModifiedBy = incoming.ModifiedBy ?? stored.ModifiedBy,
                    }
            )
            .RunAsync(ct);

        // The heartbeat sends Info.DeviceName; a stale one overwrites a rename on nomercy-tv.
        if (key == ServerNameSetting.Key)
            Info.DeviceName = value;
    }
}
