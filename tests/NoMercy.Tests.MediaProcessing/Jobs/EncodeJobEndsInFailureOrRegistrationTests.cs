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

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Newtonsoft.Json;
using NoMercy.Database;
using NoMercy.Database.Models.Encoder;
using NoMercy.Database.Models.Libraries;
using NoMercy.Database.Models.Storage;
using NoMercy.Database.Models.TvShows;
using NoMercy.Encoder.Analysis;
using NoMercy.Encoder.Decomposition;
using NoMercy.Encoder.Execution;
using NoMercy.Encoder.Hardware;
using NoMercy.Encoder.Orchestration;
using NoMercy.Encoder.Profiles;
using NoMercy.Encoder.Reconciliation;
using NoMercy.Encoder.Subtitles;
using NoMercy.MediaProcessing.Files.Parsing;
using NoMercy.MediaProcessing.Jobs.MediaJobs;
using NoMercy.MediaProcessing.Jobs.MediaJobs.Support;
using NoMercy.NmSystem.Domain;
using NoMercy.PluginSdk.Hooks;
using NoMercy.Storage;
using NoMercy.Storage.Drivers.Local;
using NoMercy.Storage.Validation;
using NoMercy.Tests.MediaProcessing.Files;

namespace NoMercy.Tests.MediaProcessing.Jobs;

/// <summary>
/// The queue worker deletes every job whose Handle returns, so a finalize that ends
/// without a registered episode must throw: only then does the queue retry it and
/// dead-letter it into FailedJobs instead of dropping it.
/// </summary>
[Trait("Category", "Unit")]
public sealed class EncodeJobEndsInFailureOrRegistrationTests : IDisposable
{
    private readonly string _tempRoot;
    private readonly int _tvId = Random.Shared.Next(800_000_000, 900_000_000);
    private readonly int _seasonId = Random.Shared.Next(800_000_000, 900_000_000);
    private readonly int _episodeId = Random.Shared.Next(800_000_000, 900_000_000);
    private readonly Ulid _libraryId = Ulid.NewUlid();
    private readonly Ulid _folderId = Ulid.NewUlid();
    private readonly Ulid _driverId = Ulid.NewUlid();
    private readonly string _groupTag = Ulid.NewUlid().ToString();
    private readonly Ulid _presetId = Ulid.NewUlid();

    public EncodeJobEndsInFailureOrRegistrationTests()
    {
        _tempRoot = Path.Combine(Path.GetTempPath(), $"nm-encode-end-{Guid.NewGuid():N}");
        Directory.CreateDirectory(_tempRoot);
        Seed();
    }

    public void Dispose()
    {
        using MediaContext cleanup = new();
        cleanup.EncodeTaskOutcomes.RemoveRange(
            cleanup.EncodeTaskOutcomes.Where(outcome => outcome.GroupTag == _groupTag)
        );
        cleanup.IncompleteEncodes.RemoveRange(
            cleanup.IncompleteEncodes.Where(row => row.MediaId == _episodeId)
        );
        cleanup.EncodingPresets.RemoveRange(
            cleanup.EncodingPresets.Where(preset => preset.Id == _presetId)
        );
        cleanup.Episodes.RemoveRange(cleanup.Episodes.Where(e => e.Id == _episodeId));
        cleanup.Seasons.RemoveRange(cleanup.Seasons.Where(s => s.Id == _seasonId));
        cleanup.Tvs.RemoveRange(cleanup.Tvs.Where(t => t.Id == _tvId));
        cleanup.FolderLibrary.RemoveRange(
            cleanup.FolderLibrary.Where(link => link.LibraryId == _libraryId)
        );
        cleanup.Folders.RemoveRange(cleanup.Folders.Where(f => f.Id == _folderId));
        cleanup.Libraries.RemoveRange(cleanup.Libraries.Where(l => l.Id == _libraryId));
        cleanup.SaveChanges();
        cleanup.Drivers.RemoveRange(cleanup.Drivers.Where(d => d.Id == _driverId));
        cleanup.SaveChanges();

        if (Directory.Exists(_tempRoot))
            Directory.Delete(_tempRoot, recursive: true);
    }

    private void Seed()
    {
        using MediaContext context = new();
        context.Drivers.Add(
            new()
            {
                Id = _driverId,
                Name = $"test-driver-{_driverId}",
                Type = "local",
            }
        );
        context.Libraries.Add(
            new()
            {
                Id = _libraryId,
                Title = "Shows",
                Type = MediaTypes.TvMediaType,
            }
        );
        context.Folders.Add(
            new()
            {
                Id = _folderId,
                Path = _tempRoot,
                DriverId = _driverId,
            }
        );
        context.FolderLibrary.Add(new(_folderId, _libraryId));
        context.Tvs.Add(
            new()
            {
                Id = _tvId,
                Title = "Made Up Show",
                Folder = "/Made.Up.Show.(2008)",
                Library = null!,
                LibraryId = _libraryId,
            }
        );
        context.Seasons.Add(
            new()
            {
                Id = _seasonId,
                TvId = _tvId,
                SeasonNumber = 4,
            }
        );
        context.Episodes.Add(
            new()
            {
                Id = _episodeId,
                TvId = _tvId,
                SeasonId = _seasonId,
                SeasonNumber = 4,
                EpisodeNumber = 4,
                Title = "Made Up Episode",
            }
        );
        context.EncodingPresets.Add(
            new()
            {
                Id = _presetId,
                Name = $"test-preset-{_presetId}",
                ProfileJson = JsonConvert.SerializeObject(
                    BuiltinPresets
                        .All()
                        .Single(profile =>
                            profile.Name == BuiltinPresets.DefaultStreamingPresetName
                        )
                ),
                Source = "test",
            }
        );
        context.SaveChanges();
    }

    private VideoEncodeJob BuildFinalizeJob(DecomposedTask[]? bundles)
    {
        LocalStorageDriver driver = new();
        IStorage storage = new LocalStorage(driver, new StoragePathGuard([], driver));
        Mock<IStorageFactory> storageFactory = new();
        storageFactory
            .Setup(factory => factory.For(It.IsAny<Ulid>(), It.IsAny<Ulid>(), It.IsAny<string>()))
            .Returns(storage);

        Mock<IMediaAnalyzer> analyzer = new();
        analyzer
            .Setup(a =>
                a.AnalyzeAsync(
                    It.IsAny<string>(),
                    It.IsAny<IStorage>(),
                    It.IsAny<CancellationToken>()
                )
            )
            .ThrowsAsync(new IOException("source not reachable in this test"));

        ServiceCollection services = new();
        services.AddSingleton(storageFactory.Object);
        services.AddSingleton<IStorageDriver>(driver);
        services.AddSingleton<ILoggerFactory>(NullLoggerFactory.Instance);
        services.AddSingleton(new Mock<IPluginMediaSourceProvider>().Object);
        services.AddSingleton(new Mock<IPluginMetadataResolver>().Object);
        services.AddSingleton(new Mock<IEncodingOrchestrator>().Object);
        services.AddSingleton(new Mock<IHardwareBenchmark>().Object);
        services.AddSingleton(new Mock<IHardwareCapabilities>().Object);
        services.AddSingleton(new Mock<IEncoderProcessRegistry>().Object);
        services.AddSingleton(analyzer.Object);
        services.AddSingleton<IFilenameParserPipeline>(TestFilenameParser.Default);
        services.AddSingleton(new Mock<ISubtitleOcrEngine>().Object);
        services.AddSingleton(new Mock<IEncodeReconciler>().Object);

        VideoEncodeJob job = new()
        {
            Id = _episodeId.ToString(),
            FolderId = _folderId,
            LibraryId = _libraryId,
            InputFile = Path.Combine(_tempRoot, "source.mkv"),
            PostEncodeScanRetryDelays = [TimeSpan.Zero],
            Coordinator = new(
                _groupTag,
                [],
                CoordinatorPhase.Finalize,
                null,
                null,
                null,
                _presetId,
                1,
                Bundles: bundles
            ),
        };
        job.InjectStorageServices(services.BuildServiceProvider());
        return job;
    }

    private DecomposedTask[] SelfFinalizedBundles() =>
        [new($"{_groupTag}-bundle-0", 0, _groupTag, EncodeTaskKind.Whole, 0, null)];

    [Fact]
    public async Task Handle_FinalizeAfterABundleFailed_ThrowsSoTheQueueRecordsTheFailure()
    {
        await using (MediaContext context = new())
        {
            context.EncodeTaskOutcomes.Add(
                new()
                {
                    TaskId = $"{_groupTag}-bundle-0",
                    ParentJobId = 0,
                    GroupTag = _groupTag,
                    Success = false,
                    ErrorMessage =
                        "Stopped retrying: the encode failed the same way twice. Encode output is truncated",
                    Kind = nameof(EncodeTaskKind.Whole),
                    CompletedAt = DateTime.UtcNow,
                }
            );
            await context.SaveChangesAsync();
        }

        VideoEncodeJob job = BuildFinalizeJob(SelfFinalizedBundles());

        Func<Task> act = job.Handle;

        await act.Should().ThrowAsync<EncodeNotFinishedException>().WithMessage("*truncated*");
    }

    [Fact]
    public async Task Handle_FinalizeWhoseOutputRegistersNoVideoFile_ThrowsSoTheQueueRecordsTheFailure()
    {
        VideoEncodeJob job = BuildFinalizeJob(SelfFinalizedBundles());

        Func<Task> act = job.Handle;

        await act.Should().ThrowAsync<EncodeNotFinishedException>().WithMessage("*not registered*");
    }

    [Fact]
    public async Task Handle_FinalizeWithAnEmptyTempDirectory_ThrowsSoTheQueueRecordsTheFailure()
    {
        VideoEncodeJob job = BuildFinalizeJob(bundles: null);

        Func<Task> act = job.Handle;

        await act.Should()
            .ThrowAsync<EncodeNotFinishedException>()
            .WithMessage("*temp folder missing or empty*");
    }
}
