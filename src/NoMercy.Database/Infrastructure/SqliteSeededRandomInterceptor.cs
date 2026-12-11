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

using System.Data.Common;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore.Diagnostics;
using NoMercy.NmSystem.Testing;

namespace NoMercy.Database;

/// <summary>
/// The test seed for SQL: SQLite's random() takes no seed, so with <see cref="RandomSeed"/> set each
/// opened connection gets a random() that starts from the seed. Every "ORDER BY random()" pick of
/// the old and the new code then gives the same row each time. Without the seed this does nothing.
/// </summary>
public sealed class SqliteSeededRandomInterceptor : DbConnectionInterceptor
{
    public override void ConnectionOpened(DbConnection connection, ConnectionEndEventData eventData)
    {
        Seed(connection);
        base.ConnectionOpened(connection, eventData);
    }

    public override Task ConnectionOpenedAsync(
        DbConnection connection,
        ConnectionEndEventData eventData,
        CancellationToken cancellationToken = default
    )
    {
        Seed(connection);
        return base.ConnectionOpenedAsync(connection, eventData, cancellationToken);
    }

    private static void Seed(DbConnection connection)
    {
        if (RandomSeed.Value is not { } seed || connection is not SqliteConnection sqlite)
            return;

        Random picks = new(seed);
        // Not long.MinValue: abs() of it overflows in SQLite.
        sqlite.CreateFunction("random", () => picks.NextInt64(long.MinValue + 1, long.MaxValue));
    }
}
