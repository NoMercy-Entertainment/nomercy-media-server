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

using FluentAssertions;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using NoMercy.Database;
using NoMercy.Database.Models.Queue;

namespace NoMercy.Tests.Database.Migrations;

/// <summary>
/// The chapter sweep schedule and the chapter backfill job are gone: the update
/// removes their rows and leaves every other schedule and job in place.
/// </summary>
[Trait("Category", "Integration")]
public class RemoveChapterSweepJobsMigrationTests : IDisposable
{
    private const string PreviousMigration = "20261123100914_RemoveMusicAnalysisJobs";

    private readonly string _databasePath = Path.Combine(
        Path.GetTempPath(),
        $"nm_remove_chapter_sweep_jobs_migration_{Guid.NewGuid():N}.db"
    );

    public void Dispose()
    {
        SqliteConnection.ClearAllPools();

        if (File.Exists(_databasePath))
            File.Delete(_databasePath);

        GC.SuppressFinalize(this);
    }

    private QueueContext OpenContext()
    {
        DbContextOptionsBuilder<QueueContext> builder = new();
        builder.UseSqlite($"Data Source={_databasePath}");

        return new(builder.Options);
    }

    [Fact]
    public async Task TheChapterSweepSchedule_IsRemoved_AndEveryOtherScheduleStays()
    {
        await using (QueueContext oldContext = OpenContext())
        {
            await oldContext.GetService<IMigrator>().MigrateAsync(PreviousMigration);

            oldContext.CronJobs.AddRange(
                new CronJob
                {
                    Name = "Chapter Segment Sweep",
                    CronExpression = "30 5 * * *",
                    JobType = "chapter-segment-sweep",
                },
                new CronJob
                {
                    Name = "Certificate Renewal",
                    CronExpression = "0 3 * * *",
                    JobType = "certificate-renewal",
                }
            );
            await oldContext.SaveChangesAsync();
        }

        await using (QueueContext upgradeContext = OpenContext())
        {
            await upgradeContext.Database.MigrateAsync();
        }

        await using QueueContext readContext = OpenContext();

        CronJob kept = await readContext.CronJobs.AsNoTracking().SingleAsync();
        kept.JobType.Should().Be("certificate-renewal");
    }

    [Fact]
    public async Task WaitingAndFailedChapterBackfillJobs_AreRemoved_AndEveryOtherJobStays()
    {
        const string backfillPayload =
            """{"$type":"NoMercy.MediaProcessing.Jobs.SegmentJobs.AnalysisChaptersJob, NoMercy.MediaProcessing","SeasonId":7}""";
        const string analysisPayload =
            """{"$type":"NoMercy.MediaProcessing.Jobs.SegmentJobs.SegmentAnalysisJob, NoMercy.MediaProcessing","SeasonId":7}""";

        await using (QueueContext oldContext = OpenContext())
        {
            await oldContext.GetService<IMigrator>().MigrateAsync(PreviousMigration);

            oldContext.QueueJobs.AddRange(
                new QueueJob
                {
                    Queue = "encoder",
                    Payload = backfillPayload,
                    PayloadHash = "backfill",
                },
                new QueueJob
                {
                    Queue = "encoder",
                    Payload = analysisPayload,
                    PayloadHash = "analysis",
                }
            );
            oldContext.FailedJobs.AddRange(
                new FailedJob
                {
                    Uuid = Guid.NewGuid(),
                    Queue = "encoder",
                    Payload = backfillPayload,
                    Exception = "failed",
                },
                new FailedJob
                {
                    Uuid = Guid.NewGuid(),
                    Queue = "encoder",
                    Payload = analysisPayload,
                    Exception = "failed",
                }
            );
            await oldContext.SaveChangesAsync();
        }

        await using (QueueContext upgradeContext = OpenContext())
        {
            await upgradeContext.Database.MigrateAsync();
        }

        await using QueueContext readContext = OpenContext();

        QueueJob waiting = await readContext.QueueJobs.AsNoTracking().SingleAsync();
        waiting.Payload.Should().Be(analysisPayload);
        FailedJob failed = await readContext.FailedJobs.AsNoTracking().SingleAsync();
        failed.Payload.Should().Be(analysisPayload);
    }
}
