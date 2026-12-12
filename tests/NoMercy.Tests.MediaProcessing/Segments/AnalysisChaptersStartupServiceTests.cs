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
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using NoMercy.Database;
using NoMercy.Database.Models.Media;
using NoMercy.Database.Models.TvShows;
using NoMercy.Database.Segments;
using NoMercy.MediaProcessing.Segments;
using NoMercy.NmSystem.Monitoring;

namespace NoMercy.Tests.MediaProcessing.Segments;

[Trait("Category", "Integration")]
public sealed class AnalysisChaptersStartupServiceTests : IDisposable
{
    private readonly SqliteConnection _connection;
    private readonly Mock<IDbContextFactory<MediaContext>> _factory = new();
    private readonly Mock<IAnalysisChapterPublisher> _publisher = new();
    private readonly Mock<IHostApplicationLifetime> _lifetime = new();
    private readonly CancellationTokenSource _started = new();

    public AnalysisChaptersStartupServiceTests()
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
            context.Database.EnsureCreated();
        _factory
            .Setup(f => f.CreateDbContextAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(() => new MediaContext(options));
        _lifetime.Setup(l => l.ApplicationStarted).Returns(_started.Token);
        _publisher
            .Setup(p => p.PublishSeasonAsync(It.IsAny<int>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(1);
        _publisher
            .Setup(p => p.PublishMovieAsync(It.IsAny<int>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(1);
        Seed(options);
    }

    public void Dispose()
    {
        _connection.Dispose();
        _started.Dispose();
    }

    [Fact]
    public async Task PassAsync_OnlySeasonsAndMoviesWithAnalysisRowsAndNoChapters_AreWritten()
    {
        using AnalysisChaptersStartupService service = Service(TimeSpan.Zero);

        int written = await service.PassAsync(CancellationToken.None);

        written.Should().Be(2);
        _publisher.Verify(p => p.PublishSeasonAsync(11, It.IsAny<CancellationToken>()), Times.Once);
        _publisher.Verify(p => p.PublishMovieAsync(21, It.IsAny<CancellationToken>()), Times.Once);
        _publisher.Verify(
            p => p.PublishSeasonAsync(It.IsNotIn(11), It.IsAny<CancellationToken>()),
            Times.Never
        );
        _publisher.Verify(
            p => p.PublishMovieAsync(It.IsNotIn(21), It.IsAny<CancellationToken>()),
            Times.Never
        );
    }

    [Fact]
    public async Task Start_WritesAfterTheHostStarted_AndNeverBefore()
    {
        TaskCompletionSource published = new(TaskCreationOptions.RunContinuationsAsynchronously);
        _publisher
            .Setup(p => p.PublishSeasonAsync(It.IsAny<int>(), It.IsAny<CancellationToken>()))
            .Callback(() => published.TrySetResult())
            .ReturnsAsync(1);
        using AnalysisChaptersStartupService service = Service(TimeSpan.Zero);

        Task start = service.StartAsync(CancellationToken.None);
        start.IsCompleted.Should().BeTrue("StartAsync must return before the pass runs");
        await Task.Delay(100);
        _publisher.Verify(
            p => p.PublishSeasonAsync(It.IsAny<int>(), It.IsAny<CancellationToken>()),
            Times.Never
        );

        await _started.CancelAsync();
        await published.Task.WaitAsync(TimeSpan.FromSeconds(10));
        await service.StopAsync(CancellationToken.None);
    }

    private AnalysisChaptersStartupService Service(TimeSpan grace)
    {
        ServiceProvider provider = new ServiceCollection()
            .AddSingleton(_publisher.Object)
            .BuildServiceProvider();
        return new(
            _lifetime.Object,
            _factory.Object,
            provider.GetRequiredService<IServiceScopeFactory>(),
            new MediaActivityMonitor(),
            NullLogger<AnalysisChaptersStartupService>.Instance,
            grace
        );
    }

    private static void Seed(DbContextOptions<MediaContext> options)
    {
        using MediaContext context = new(options);
        context.Tvs.Add(
            new Tv
            {
                Id = 1,
                Title = "A Show",
                LibraryId = Ulid.NewUlid(),
            }
        );
        context.Episodes.AddRange(
            Episode(111, 11),
            Episode(112, 11),
            Episode(121, 12),
            Episode(131, 13)
        );
        AddEpisodeFile(context, 111, "[]");
        AddEpisodeFile(context, 112, null);
        AddEpisodeFile(
            context,
            121,
            "[{\"id\":0,\"start_time\":0,\"end_time\":5000,\"title\":\"Part A\"}]"
        );
        AddEpisodeFile(context, 131, "[]");
        foreach (int episodeId in new[] { 111, 121 })
            context.ContentSegments.Add(Analysis(episodeId, null));

        AddMovieFile(context, 21, "[]");
        AddMovieFile(context, 22, "[]");
        context.ContentSegments.Add(Analysis(null, 21));
        context.SaveChanges();
    }

    private static ContentSegment Analysis(int? episodeId, int? movieId) =>
        new()
        {
            EpisodeId = episodeId,
            MovieId = movieId,
            SegmentType = ContentSegmentType.Credits,
            StartSeconds = 100,
            EndSeconds = 120,
            Source = ContentSegmentSource.Analysis,
        };

    private static Episode Episode(int id, int seasonId) =>
        new()
        {
            Id = id,
            TvId = 1,
            SeasonId = seasonId,
            EpisodeNumber = 1,
            SeasonNumber = 1,
        };

    private static void AddEpisodeFile(MediaContext context, int episodeId, string? chapters) =>
        AddFile(context, episodeId, null, chapters);

    private static void AddMovieFile(MediaContext context, int movieId, string? chapters) =>
        AddFile(context, null, movieId, chapters);

    private static void AddFile(
        MediaContext context,
        int? episodeId,
        int? movieId,
        string? chapters
    )
    {
        Ulid id = Ulid.NewUlid();
        Metadata metadata = new() { Filename = $"{id}.m3u8", HostFolder = $"/media/{id}" };
        metadata._chapters = chapters;
        context.Metadata.Add(metadata);
        context.VideoFiles.Add(
            new VideoFile
            {
                Id = id,
                Filename = metadata.Filename,
                HostFolder = metadata.HostFolder,
                Folder = metadata.HostFolder,
                EpisodeId = episodeId,
                MovieId = movieId,
                MetadataId = metadata.Id,
            }
        );
    }
}
