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
using Microsoft.Extensions.Logging;
using NoMercy.Database;
using NoMercy.Database.Models.Media;
using NoMercy.MediaProcessing.Jobs.MediaJobs;
using NoMercy.Tests.Database.Queries;

namespace NoMercy.Tests.MediaProcessing.Jobs;

public class EncodingHistoryRecorderTests
{
    private sealed class FailingSaveContext(DbContextOptions<MediaContext> options)
        : MediaContext(options)
    {
        public override Task<int> SaveChangesAsync(CancellationToken cancellationToken = default) =>
            throw new InvalidOperationException("disk full");
    }

    private sealed record LogEntry(LogLevel Level, string Message, Exception? Exception);

    private sealed class ListLogger : ILogger
    {
        public List<LogEntry> Entries { get; } = [];

        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(
            LogLevel logLevel,
            EventId eventId,
            TState state,
            Exception? exception,
            Func<TState, Exception?, string> formatter
        ) => Entries.Add(new(logLevel, formatter(state, exception), exception));
    }

    private static EncodingHistory Entry() =>
        new()
        {
            InputPath = "/media/example.mkv",
            OutputPath = "/out/example",
            ProfileName = "profile",
            EncoderUsed = "libx264",
        };

    [Fact]
    public async Task TryRecordAsync_Success_PersistsTheHistoryRow()
    {
        using InMemoryMedia media = new();
        await using MediaContext writer = media.CreateDbContext();
        EncodingHistory entry = Entry();

        bool recorded = await EncodingHistoryRecorder.TryRecordAsync(
            context: writer,
            entry: entry,
            jobId: "example-encode",
            log: new ListLogger()
        );

        recorded.Should().BeTrue();
        await using MediaContext reader = media.CreateDbContext();
        EncodingHistory saved = await reader.EncodingHistory.AsNoTracking().SingleAsync();
        saved.Id.Should().Be(entry.Id);
        saved.InputPath.Should().Be(entry.InputPath);
        saved.OutputPath.Should().Be(entry.OutputPath);
    }

    [Fact]
    public async Task TryRecordAsync_SaveFails_LogsWarningWithJobIdAndExceptionAndReturnsFalse()
    {
        using SqliteConnection connection = new("DataSource=:memory:");
        connection.Open();
        DbContextOptions<MediaContext> options = new DbContextOptionsBuilder<MediaContext>()
            .UseSqlite(connection)
            .Options;
        await using FailingSaveContext context = new(options);
        ListLogger log = new();
        string jobId = Guid.NewGuid().ToString();

        bool recorded = await EncodingHistoryRecorder.TryRecordAsync(context, Entry(), jobId, log);

        recorded.Should().BeFalse();
        LogEntry warning = log
            .Entries.Should()
            .ContainSingle(e => e.Level == LogLevel.Warning)
            .Subject;
        warning.Message.Should().Contain(jobId);
        warning.Exception.Should().BeOfType<InvalidOperationException>();
    }

    [Fact]
    public async Task TryRecordAsync_SaveFails_LeavesNoPendingRowForTheNextSave()
    {
        using SqliteConnection connection = new("DataSource=:memory:");
        connection.Open();
        DbContextOptions<MediaContext> options = new DbContextOptionsBuilder<MediaContext>()
            .UseSqlite(connection)
            .Options;
        await using FailingSaveContext context = new(options);
        EncodingHistory entry = Entry();

        await EncodingHistoryRecorder.TryRecordAsync(context, entry, "job-1", new ListLogger());

        context.Entry(entry).State.Should().Be(EntityState.Detached);
    }
}
