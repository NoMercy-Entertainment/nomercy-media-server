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
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using NoMercy.Database;
using NoMercy.Database.Models.Libraries;
using NoMercy.MediaProcessing.Common;

namespace NoMercy.Tests.MediaProcessing.Jobs;

public sealed class ImportFailureRecorderTests
{
    [Fact]
    public async Task A_new_failure_id_is_created_after_the_sqlite_lookup()
    {
        await using SqliteConnection connection = new("Data Source=:memory:");
        await connection.OpenAsync();
        LookupClock clock = new();
        DbContextOptions<MediaContext> options = new DbContextOptionsBuilder<MediaContext>()
            .UseSqlite(connection)
            .AddInterceptors(clock)
            .Options;
        await using MediaContext context = new(options);
        await context.Database.EnsureCreatedAsync();

        await ImportFailureRecorder.RecordAsync(
            context: context,
            jobType: "ExampleImportJob",
            filePath: "/example/film.mkv",
            libraryId: null,
            errorMessage: "Example failure"
        );

        long firstTickAfterLookup = Assert.IsType<long>(clock.FirstTickAfterLookup);
        ImportFailure failure = await context.ImportFailures.AsNoTracking().SingleAsync();
        failure
            .Id.Time.ToUnixTimeMilliseconds()
            .Should()
            .BeGreaterThanOrEqualTo(firstTickAfterLookup);
    }

    private sealed class LookupClock : DbCommandInterceptor
    {
        public long? FirstTickAfterLookup { get; private set; }

        public override async ValueTask<DbDataReader> ReaderExecutedAsync(
            DbCommand command,
            CommandExecutedEventData eventData,
            DbDataReader result,
            CancellationToken cancellationToken = default
        )
        {
            if (
                FirstTickAfterLookup is not null
                || eventData.CommandSource != CommandSource.LinqQuery
            )
                return result;

            using CancellationTokenSource deadline =
                CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            deadline.CancelAfter(TimeSpan.FromSeconds(2));
            long lookupTick = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
            long now;
            // Separate IDs allocated before the lookup from IDs allocated after it.
            do
            {
                deadline.Token.ThrowIfCancellationRequested();
                await Task.Yield();
                now = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
            } while (now <= lookupTick);

            FirstTickAfterLookup = now;
            return result;
        }
    }
}
