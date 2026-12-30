// -----------------------------------------------------------------------------
//  Copyright (c) 2024-present NoMercy Entertainment. All rights reserved.
//
//  This file is part of NoMercy MediaServer, source-available software (NOT open
//  source). Personal use and contributions are welcome; distribution, resale,
//  relicensing, and commercial exploitation are prohibited without explicit
//  written consent. See LICENSE for full terms. Distributed WITHOUT ANY WARRANTY.
//  SPDX-License-Identifier: LicenseRef-NoMercy-Proprietary
// -----------------------------------------------------------------------------

using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using NoMercy.Database;
using NoMercy.Database.Queries.Maintenance;

namespace NoMercy.Tests.Database.Queries;

public sealed class MigrationQueriesTests
{
    private const string First = "20250101000000_Sample";
    private const string Second = "20250201000000_Other";

    [Fact]
    public void Repeated_stamp_keeps_one_history_entry()
    {
        using InMemoryMedia media = new();
        using MediaContext context = media.CreateDbContext();
        MigrationQueries.Stamp(context, First);
        MigrationQueries.Stamp(context, First);
        context.Database.GetAppliedMigrations().Should().Equal(First);
    }

    [Fact]
    public void Unstamp_preserves_other_migrations()
    {
        using InMemoryMedia media = new();
        using MediaContext context = media.CreateDbContext();
        MigrationQueries.Stamp(context, First);
        MigrationQueries.Stamp(context, Second);
        MigrationQueries.Unstamp(context, First);
        context.Database.GetAppliedMigrations().Should().Equal(Second);
    }

    [Fact]
    public void Clear_lock_only_reports_a_removed_lock()
    {
        using InMemoryMedia media = new();
        using MediaContext context = media.CreateDbContext();
        context.Database.ExecuteSqlRaw("CREATE TABLE __EFMigrationsLock (Id INTEGER PRIMARY KEY)");
        context.Database.ExecuteSqlRaw("INSERT INTO __EFMigrationsLock VALUES (1)");
        MigrationQueries.ClearLock(context.Database.GetDbConnection()).Should().BeTrue();
        MigrationQueries.ClearLock(context.Database.GetDbConnection()).Should().BeFalse();
    }
}
