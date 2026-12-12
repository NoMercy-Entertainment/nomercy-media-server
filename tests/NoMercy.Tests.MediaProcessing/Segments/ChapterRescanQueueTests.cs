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

using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Moq;
using NoMercy.Database;
using NoMercy.Database.Models.TvShows;
using NoMercy.MediaProcessing.Jobs.MediaJobs;
using NoMercy.MediaProcessing.Segments;
using IMediaJobDispatcher = NoMercy.MediaProcessing.Jobs.IJobDispatcher;

namespace NoMercy.Tests.MediaProcessing.Segments;

[Trait("Category", "Integration")]
public sealed class ChapterRescanQueueTests : IDisposable
{
    private static readonly Ulid LibraryId = Ulid.NewUlid();
    private readonly SqliteConnection _connection;
    private readonly Mock<IDbContextFactory<MediaContext>> _factory = new();

    public ChapterRescanQueueTests()
    {
        _connection = new("Data Source=:memory:");
        _connection.Open();
        using (SqliteCommand fkOff = _connection.CreateCommand())
        {
            fkOff.CommandText = "PRAGMA foreign_keys = OFF;";
            fkOff.ExecuteNonQuery();
        }

        DbContextOptions<MediaContext> options = new DbContextOptionsBuilder<MediaContext>()
            .UseSqlite(_connection)
            .Options;
        using (MediaContext context = new(options))
        {
            context.Database.EnsureCreated();
            context.Tvs.Add(
                new Tv
                {
                    Id = 1,
                    Title = "A Show",
                    LibraryId = LibraryId,
                }
            );
            context.Episodes.AddRange(Episode(111), Episode(112));
            context.SaveChanges();
        }

        _factory
            .Setup(f => f.CreateDbContextAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(() => new MediaContext(options));
    }

    public void Dispose() => _connection.Dispose();

    [Fact]
    public async Task QueueAsync_TwoEpisodesOfOneShow_QueueOneFileScanForTheShow()
    {
        Mock<IMediaJobDispatcher> dispatcher = new();
        ResolvedSegmentSource[] items =
        [
            new(111, null, new(Mock.Of<NoMercy.Storage.IStorage>(), "a", 0, "a")),
            new(112, null, new(Mock.Of<NoMercy.Storage.IStorage>(), "b", 0, "b")),
        ];

        await new ChapterRescanQueue(_factory.Object, dispatcher.Object).QueueAsync(
            items,
            CancellationToken.None
        );

        dispatcher.Verify(d => d.DispatchJob<FileRescanJob>(1, LibraryId), Times.Once);
        dispatcher.Verify(
            d => d.DispatchJob<FileRescanJob>(It.IsAny<int>(), It.IsAny<Ulid>()),
            Times.Once
        );
    }

    private static Episode Episode(int id) =>
        new()
        {
            Id = id,
            TvId = 1,
            SeasonId = 11,
            EpisodeNumber = 1,
            SeasonNumber = 1,
        };
}
