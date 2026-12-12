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
using NoMercy.Encoder.PostProcess;
using NoMercy.MediaProcessing.Segments;
using NoMercy.NmSystem.Monitoring;
using NoMercy.Storage;
using NoMercy.Storage.Drivers.Local;

namespace NoMercy.Tests.MediaProcessing.Segments;

[Trait("Category", "Integration")]
public sealed class AnalysisChaptersStartupPassTests : IDisposable
{
    private const string NamedChapters =
        "[{\"id\":0,\"start_time\":0,\"end_time\":5000,\"title\":\"Part A\"},{\"id\":1,\"start_time\":5000,\"end_time\":9000,\"title\":\"Part B\"}]";
    private const string UnnamedChapters =
        "[{\"id\":0,\"start_time\":0,\"end_time\":5000,\"title\":\"Chapter 1\"},{\"id\":1,\"start_time\":5000,\"end_time\":9000,\"title\":\"Chapter 2\"}]";

    private readonly string _root = Path.Combine(
        Path.GetTempPath(),
        "nm-startup-pass-" + Guid.NewGuid().ToString("N")
    );
    private readonly SqliteConnection _connection;
    private readonly DbContextOptions<MediaContext> _options;
    private readonly Mock<ISegmentSourceResolver> _resolver = new();
    private readonly Mock<IChapterSegmentRepository> _segments = new();
    private readonly IStorage _storage = new LocalStorage(
        new LocalStorageDriver(),
        new([], new LocalStorageDriver())
    );

    public AnalysisChaptersStartupPassTests()
    {
        _connection = new("Data Source=:memory:");
        _connection.Open();
        using (SqliteCommand fkOff = _connection.CreateCommand())
        {
            fkOff.CommandText = "PRAGMA foreign_keys = OFF;";
            fkOff.ExecuteNonQuery();
        }

        _options = new DbContextOptionsBuilder<MediaContext>().UseSqlite(_connection).Options;
        using (MediaContext context = new(_options))
            context.Database.EnsureCreated();
        Seed();

        _segments
            .Setup(s =>
                s.GetSegmentsAsync(
                    It.IsAny<IReadOnlyList<int>>(),
                    It.IsAny<IReadOnlyList<int>>(),
                    It.IsAny<CancellationToken>()
                )
            )
            .ReturnsAsync([Credits(111), Credits(121), Credits(131)]);
        foreach ((int seasonId, int episodeId) in new[] { (11, 111), (12, 121), (13, 131) })
        {
            Directory.CreateDirectory(FolderOf(episodeId));
            _resolver
                .Setup(r => r.ResolveSeasonAsync(seasonId, It.IsAny<CancellationToken>()))
                .ReturnsAsync([
                    new ResolvedSegmentSource(episodeId, null, new(_storage, "unused", 0, "unused"))
                    {
                        ItemFolder = FolderOf(episodeId),
                        DurationSeconds = 130,
                    },
                ]);
        }
    }

    public void Dispose()
    {
        _connection.Dispose();
        Directory.Delete(_root, true);
    }

    [Fact]
    public async Task PassAsync_WritesOnlyMissingAndBrokenItems_AndNothingTheSecondTime()
    {
        await File.WriteAllTextAsync(
            Path.Combine(FolderOf(121), "chapters.vtt"),
            "WEBVTT\n\nChapter 1\n00:00:00.000 --> 00:00:05.000\nChapter 1\n\nChapter 2\n00:00:05.000 --> 00:00:09.000\nChapter 2\n"
        );
        using AnalysisChaptersStartupService service = Service();

        int first = await service.PassAsync(CancellationToken.None);
        int second = await service.PassAsync(CancellationToken.None);

        first.Should().Be(2);
        second.Should().Be(0);
        File.Exists(Path.Combine(FolderOf(111), "chapters.vtt")).Should().BeTrue();
        ChapterFileMark
            .IsFromAnalysis(
                await File.ReadAllTextAsync(Path.Combine(FolderOf(121), "chapters.vtt"))
            )
            .Should()
            .BeTrue();
        File.Exists(Path.Combine(FolderOf(131), "chapters.vtt")).Should().BeFalse();
        _resolver.Verify(r => r.ResolveSeasonAsync(13, It.IsAny<CancellationToken>()), Times.Never);
        _resolver.Verify(r => r.ResolveSeasonAsync(14, It.IsAny<CancellationToken>()), Times.Never);
    }

    private string FolderOf(int episodeId) => Path.Combine(_root, episodeId.ToString());

    private AnalysisChaptersStartupService Service()
    {
        Mock<IChapterRescanQueue> rescan = new();
        ServiceProvider provider = new ServiceCollection()
            .AddSingleton<IAnalysisChapterPublisher>(
                new AnalysisChapterPublisher(
                    _resolver.Object,
                    _segments.Object,
                    storage => new ChapterWriter(storage),
                    rescan.Object,
                    NullLogger<AnalysisChapterPublisher>.Instance
                )
            )
            .BuildServiceProvider();
        Mock<IDbContextFactory<MediaContext>> factory = new();
        factory
            .Setup(f => f.CreateDbContextAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(() => new MediaContext(_options));
        Mock<IHostApplicationLifetime> lifetime = new();
        return new(
            lifetime.Object,
            factory.Object,
            provider.GetRequiredService<IServiceScopeFactory>(),
            new MediaActivityMonitor(),
            NullLogger<AnalysisChaptersStartupService>.Instance,
            TimeSpan.Zero
        );
    }

    private static ContentSegment Credits(int episodeId) =>
        new()
        {
            EpisodeId = episodeId,
            SegmentType = ContentSegmentType.Credits,
            StartSeconds = 100,
            EndSeconds = 120,
            Source = ContentSegmentSource.Analysis,
        };

    private void Seed()
    {
        using MediaContext context = new(_options);
        context.Tvs.Add(
            new Tv
            {
                Id = 1,
                Title = "A Show",
                LibraryId = Ulid.NewUlid(),
            }
        );
        (int Episode, int Season, string? Chapters)[] items =
        [
            (111, 11, null),
            (121, 12, UnnamedChapters),
            (131, 13, NamedChapters),
            (141, 14, null),
        ];
        foreach ((int episodeId, int seasonId, string? chapters) in items)
        {
            context.Episodes.Add(
                new Episode
                {
                    Id = episodeId,
                    TvId = 1,
                    SeasonId = seasonId,
                    EpisodeNumber = 1,
                    SeasonNumber = 1,
                }
            );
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
                    MetadataId = metadata.Id,
                }
            );
        }

        foreach (int episodeId in new[] { 111, 121, 131 })
            context.ContentSegments.Add(Credits(episodeId));
        context.SaveChanges();
    }
}
