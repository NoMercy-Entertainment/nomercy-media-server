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

using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using NoMercy.Encoder.Codecs;
using NoMercy.Encoder.Commands;
using NoMercy.Encoder.Orchestration;
using NoMercy.Encoder.Pipeline;
using NoMercy.Encoder.Pipeline.Resume;
using NoMercy.Encoder.Progress;
using NoMercy.Encoder.Strategies;
using NoMercy.Storage;
using NoMercy.Storage.Drivers.Local;
using Container = NoMercy.Encoder.Profiles.Container;

namespace NoMercy.Tests.Encoder.Orchestration;

public sealed class SourceStagerTests : IDisposable
{
    private readonly string _root = Path.Combine(
        Path.GetTempPath(),
        $"nm-stager-{Guid.NewGuid():N}"
    );

    public SourceStagerTests()
    {
        Directory.CreateDirectory(_root);
    }

    public void Dispose()
    {
        Directory.Delete(_root, recursive: true);
    }

    private string WriteSource(int length)
    {
        byte[] bytes = new byte[length];
        new Random(7).NextBytes(bytes);
        string path = Path.Combine(_root, $"source-{Guid.NewGuid():N}.mkv");
        File.WriteAllBytes(path, bytes);
        return path;
    }

    private SourceStager BuildStager(
        ILogger logger,
        Func<string, bool> isNetworkPath,
        long freeBytes,
        SourceStagingOptions? options = null
    ) =>
        new(
            options: options ?? new() { BlockSizeBytes = 4096, ParallelReaders = 4 },
            logger: logger,
            stagingRoot: Path.Combine(_root, "staging"),
            isNetworkPath: isNetworkPath,
            freeBytes: _ => freeBytes
        );

    [Fact]
    public async Task TryStageAsync_NetworkSourceWithRoom_CopiesIdenticalBytesAndRemovesCopyOnDispose()
    {
        string source = WriteSource(length: 3 * 4096 + 123);
        SourceStager stager = BuildStager(
            NullLogger.Instance,
            isNetworkPath: _ => true,
            freeBytes: long.MaxValue
        );

        string stagedPath;
        await using (
            LocalPathLease? staged = await stager.TryStageAsync(source, CancellationToken.None)
        )
        {
            staged.Should().NotBeNull();
            stagedPath = staged!.Path;
            stagedPath.Should().NotBe(source);
            File.ReadAllBytes(stagedPath).Should().Equal(File.ReadAllBytes(source));
            staged.IsStaged.Should().BeTrue();
        }

        File.Exists(stagedPath).Should().BeFalse();
        File.Exists(source).Should().BeTrue();
    }

    [Fact]
    public async Task TryStageAsync_NotEnoughRoom_DoesNotCopyAndLogsReason()
    {
        string source = WriteSource(length: 10_000);
        CapturingLogger logger = new();
        SourceStagingOptions options = new() { FreeSpaceMarginBytes = 5_000 };
        SourceStager stager = BuildStager(
            logger,
            isNetworkPath: _ => true,
            freeBytes: 14_999,
            options: options
        );

        LocalPathLease? staged = await stager.TryStageAsync(source, CancellationToken.None);

        staged.Should().BeNull();
        Directory.Exists(Path.Combine(_root, "staging")).Should().BeFalse();
        logger.Lines.Should().ContainSingle(l => l.Contains("not enough free space"));
    }

    [Fact]
    public async Task TryStageAsync_LocalSource_ReturnsNullWithoutLogging()
    {
        string source = WriteSource(length: 100);
        CapturingLogger logger = new();
        SourceStager stager = BuildStager(
            logger,
            isNetworkPath: _ => false,
            freeBytes: long.MaxValue
        );

        LocalPathLease? staged = await stager.TryStageAsync(source, CancellationToken.None);

        staged.Should().BeNull();
        logger.Lines.Should().BeEmpty();
    }

    [Fact]
    public async Task TryStageAsync_Disabled_ReturnsNull()
    {
        string source = WriteSource(length: 100);
        SourceStager stager = BuildStager(
            NullLogger.Instance,
            isNetworkPath: _ => true,
            freeBytes: long.MaxValue,
            options: new() { Enabled = false }
        );

        LocalPathLease? staged = await stager.TryStageAsync(source, CancellationToken.None);

        staged.Should().BeNull();
    }

    [Fact]
    public async Task TryStageAsync_SingleReaderSetting_StillCopiesIdenticalBytes()
    {
        string source = WriteSource(length: 10 * 4096);
        SourceStager stager = BuildStager(
            NullLogger.Instance,
            isNetworkPath: _ => true,
            freeBytes: long.MaxValue,
            options: new() { BlockSizeBytes = 4096, ParallelReaders = 1 }
        );

        await using LocalPathLease? staged = await stager.TryStageAsync(
            source,
            CancellationToken.None
        );

        File.ReadAllBytes(staged!.Path).Should().Equal(File.ReadAllBytes(source));
    }

    [Fact]
    public async Task TryStageAsync_SameSourceTwice_GivesSamePathAndWriteTimeSoTheResumeHashMatches()
    {
        string source = WriteSource(length: 3 * 4096);
        SourceStager stager = BuildStager(
            NullLogger.Instance,
            isNetworkPath: _ => true,
            freeBytes: long.MaxValue
        );

        string first;
        string second;
        await using (LocalPathLease? a = await stager.TryStageAsync(source, CancellationToken.None))
        {
            first = a!.Path;
        }
        await using (LocalPathLease? b = await stager.TryStageAsync(source, CancellationToken.None))
        {
            second = b!.Path;
            File.GetLastWriteTimeUtc(second).Should().Be(File.GetLastWriteTimeUtc(source));
        }

        second.Should().Be(first);
        EncodeResumeMarker
            .HashArguments([new FfmpegCommand("ffmpeg", ["-i", first], null)])
            .Should()
            .Be(
                EncodeResumeMarker.HashArguments([
                    new FfmpegCommand("ffmpeg", ["-i", second], null),
                ])
            );
    }

    [Fact]
    public async Task TryStageAsync_CompleteCopyExists_IsReusedWithoutCopying()
    {
        string source = WriteSource(length: 3 * 4096);
        SourceStager stager = BuildStager(
            NullLogger.Instance,
            isNetworkPath: _ => true,
            freeBytes: long.MaxValue
        );
        using CancellationTokenSource stopping = new();
        await stopping.CancelAsync();
        string stagedPath;
        await using (
            LocalPathLease? first = await stager.TryStageAsync(
                source,
                CancellationToken.None,
                stopping.Token
            )
        )
        {
            stagedPath = first!.Path;
        }
        File.Exists(stagedPath).Should().BeTrue();
        DateTime stamp = File.GetLastWriteTimeUtc(stagedPath);
        byte[] marker = new byte[3 * 4096];
        Array.Fill(marker, (byte)42);
        File.WriteAllBytes(stagedPath, marker);
        File.SetLastWriteTimeUtc(stagedPath, stamp);

        await using LocalPathLease? second = await stager.TryStageAsync(
            source,
            CancellationToken.None
        );

        File.ReadAllBytes(second!.Path).Should().Equal(marker);
    }

    [Fact]
    public async Task TryStageAsync_PartialFileLyingAround_IsNeverUsedAsInput()
    {
        string source = WriteSource(length: 3 * 4096);
        SourceStager stager = BuildStager(
            NullLogger.Instance,
            isNetworkPath: _ => true,
            freeBytes: long.MaxValue
        );
        string probe;
        await using (LocalPathLease? p = await stager.TryStageAsync(source, CancellationToken.None))
        {
            probe = p!.Path;
        }
        File.WriteAllBytes(probe + ".partial", new byte[3 * 4096]);

        await using LocalPathLease? staged = await stager.TryStageAsync(
            source,
            CancellationToken.None
        );

        staged!.Path.EndsWith(".partial").Should().BeFalse();
        File.ReadAllBytes(staged.Path).Should().Equal(File.ReadAllBytes(source));
        File.Exists(probe + ".partial").Should().BeFalse();
    }

    [Fact]
    public async Task TryStageAsync_HostStopping_KeepsTheCopyForTheResumedRun()
    {
        string source = WriteSource(length: 4096);
        SourceStager stager = BuildStager(
            NullLogger.Instance,
            isNetworkPath: _ => true,
            freeBytes: long.MaxValue
        );
        using CancellationTokenSource stopping = new();
        string stagedPath;
        await using (
            LocalPathLease? lease = await stager.TryStageAsync(
                source,
                CancellationToken.None,
                stopping.Token
            )
        )
        {
            stagedPath = lease!.Path;
            await stopping.CancelAsync();
        }

        File.Exists(stagedPath).Should().BeTrue();
    }

    [Fact]
    public void SweepStale_RemovesOnlyEntriesOlderThanTheSetting()
    {
        string root = Path.Combine(_root, "staging");
        Directory.CreateDirectory(root);
        string old = Path.Combine(root, "old.mkv");
        string fresh = Path.Combine(root, "fresh.mkv");
        File.WriteAllBytes(old, [1]);
        File.WriteAllBytes(fresh, [1]);
        File.SetCreationTimeUtc(old, DateTime.UtcNow.AddHours(-49));

        SourceStager.SweepStale(root, TimeSpan.FromHours(48), NullLogger.Instance);

        File.Exists(old).Should().BeFalse();
        File.Exists(fresh).Should().BeTrue();
    }

    [Fact]
    public async Task TryStageAsync_KeepAfterDispose_LeavesTheCopyUntilReleased()
    {
        string source = WriteSource(length: 3 * 4096);
        SourceStager stager = BuildStager(
            NullLogger.Instance,
            isNetworkPath: _ => true,
            freeBytes: long.MaxValue
        );

        string stagedPath;
        await using (
            LocalPathLease? staged = await stager.TryStageAsync(
                source,
                CancellationToken.None,
                keepAfterDispose: true
            )
        )
        {
            stagedPath = staged!.Path;
        }

        File.Exists(stagedPath).Should().BeTrue();

        stager.Release(source);

        File.Exists(stagedPath).Should().BeFalse();
        File.Exists(source).Should().BeTrue();
    }

    [Fact]
    public async Task TryStageAsync_KeptCopyThenSecondStage_ReusesTheCopyWithoutCopyingAgain()
    {
        string source = WriteSource(length: 3 * 4096);
        CapturingLogger logger = new();
        SourceStager stager = BuildStager(
            logger,
            isNetworkPath: _ => true,
            freeBytes: long.MaxValue
        );

        await using (
            await stager.TryStageAsync(source, CancellationToken.None, keepAfterDispose: true)
        ) { }
        await using (
            LocalPathLease? second = await stager.TryStageAsync(
                source,
                CancellationToken.None,
                keepAfterDispose: true
            )
        )
        {
            second.Should().NotBeNull();
        }

        logger.Lines.Count(l => l.Contains("Staged source for encoding")).Should().Be(1);
        logger.Lines.Count(l => l.Contains("Reusing staged source copy")).Should().Be(1);
        stager.Release(source);
    }

    [Fact]
    public void Release_SourceWithoutCopy_LeavesTheSourceAlone()
    {
        string source = WriteSource(length: 100);
        SourceStager stager = BuildStager(
            NullLogger.Instance,
            isNetworkPath: _ => true,
            freeBytes: long.MaxValue
        );

        stager.Release(source);

        File.Exists(source).Should().BeTrue();
    }

    [Fact]
    public async Task EncodeAsync_KeepSourceCopyRequested_AsksTheStagerToKeepTheCopy()
    {
        string share = WriteSource(length: 5_000);
        Mock<ISourceStager> stager = new();
        stager
            .Setup(s =>
                s.TryStageAsync(
                    share,
                    It.IsAny<CancellationToken>(),
                    It.IsAny<CancellationToken>(),
                    It.IsAny<bool>()
                )
            )
            .ReturnsAsync((LocalPathLease?)null);
        Mock<IStorage> storage = new();
        storage
            .Setup(s => s.AcquireLocalPathAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((string _, CancellationToken _) => new LocalPathLease(share));
        storage.Setup(s => s.Driver).Returns(new LocalStorageDriver());
        Mock<IEncodingStrategy> strategy = new();
        strategy.Setup(s => s.Format).Returns(OutputFormat.Hls);
        strategy.Setup(s => s.EncodeMode).Returns(EncodeMode.SinglePass);
        strategy
            .Setup(s =>
                s.EncodeAsync(
                    It.IsAny<EncodingRequest>(),
                    It.IsAny<IProgressObserver?>(),
                    It.IsAny<CancellationToken>()
                )
            )
            .ReturnsAsync(
                new EncodingResult(
                    Success: true,
                    OutputPath: "/out",
                    Duration: TimeSpan.Zero,
                    Error: null,
                    Metrics: new(0, 0, 0, "test", null)
                )
            );
        Mock<IStrategyResolver> resolver = new();
        resolver
            .Setup(r => r.Resolve(OutputFormat.Hls, EncodeMode.SinglePass))
            .Returns(strategy.Object);
        EncodingOrchestrator orchestrator = new(
            resolver.Object,
            storage.Object,
            new Mock<IEncoder>().Object,
            NullLogger<EncodingOrchestrator>.Instance,
            sourceStager: stager.Object
        );
        EncodingRequest request = new(
            InputPath: share,
            OutputDirectory: $"nm-orch-{Guid.NewGuid():N}",
            Profile: new(
                Id: Ulid.NewUlid(),
                Name: "Test",
                Container: Container.HlsTs,
                Video: null,
                Audio: [],
                Subtitles: [],
                EncodeMode: EncodeMode.SinglePass
            )
        )
        {
            KeepSourceCopy = true,
        };

        await orchestrator.EncodeAsync(request);

        stager.Verify(
            s =>
                s.TryStageAsync(
                    share,
                    It.IsAny<CancellationToken>(),
                    It.IsAny<CancellationToken>(),
                    true
                ),
            Times.Once
        );
    }

    [Fact]
    public async Task EncodeAsync_StagedShareSource_StrategyReadsStagedPathAndCopyIsRemoved()
    {
        string share = WriteSource(length: 5_000);
        string stagedFile = Path.Combine(_root, "staged-copy.mkv");
        File.WriteAllBytes(stagedFile, File.ReadAllBytes(share));

        Mock<ISourceStager> stager = new();
        stager
            .Setup(s =>
                s.TryStageAsync(
                    share,
                    It.IsAny<CancellationToken>(),
                    It.IsAny<CancellationToken>(),
                    It.IsAny<bool>()
                )
            )
            .ReturnsAsync(
                new LocalPathLease(
                    stagedFile,
                    () =>
                    {
                        File.Delete(stagedFile);
                        return ValueTask.CompletedTask;
                    }
                )
            );

        Mock<IStorage> storage = new();
        storage
            .Setup(s => s.AcquireLocalPathAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((string _, CancellationToken _) => new LocalPathLease(share));
        storage.Setup(s => s.Driver).Returns(new LocalStorageDriver());

        List<string> seenInputs = [];
        Mock<IEncodingStrategy> strategy = new();
        strategy.Setup(s => s.Format).Returns(OutputFormat.Hls);
        strategy.Setup(s => s.EncodeMode).Returns(EncodeMode.SinglePass);
        strategy
            .Setup(s =>
                s.EncodeAsync(
                    It.IsAny<EncodingRequest>(),
                    It.IsAny<IProgressObserver?>(),
                    It.IsAny<CancellationToken>()
                )
            )
            .Callback<EncodingRequest, IProgressObserver?, CancellationToken>(
                (r, _, _) =>
                {
                    seenInputs.Add(r.InputPath);
                    File.Exists(r.InputPath).Should().BeTrue();
                }
            )
            .ReturnsAsync(
                new EncodingResult(
                    Success: true,
                    OutputPath: "/out",
                    Duration: TimeSpan.Zero,
                    Error: null,
                    Metrics: new(0, 0, 0, "test", null)
                )
            );
        Mock<IStrategyResolver> resolver = new();
        resolver
            .Setup(r => r.Resolve(OutputFormat.Hls, EncodeMode.SinglePass))
            .Returns(strategy.Object);

        EncodingOrchestrator orchestrator = new(
            resolver.Object,
            storage.Object,
            new Mock<IEncoder>().Object,
            NullLogger<EncodingOrchestrator>.Instance,
            sourceStager: stager.Object
        );
        EncodingRequest request = new(
            InputPath: share,
            OutputDirectory: $"nm-orch-{Guid.NewGuid():N}",
            Profile: new(
                Id: Ulid.NewUlid(),
                Name: "Test",
                Container: Container.HlsTs,
                Video: null,
                Audio: [],
                Subtitles: [],
                EncodeMode: EncodeMode.SinglePass
            )
        );

        EncodingResult result = await orchestrator.EncodeAsync(request);

        result.Success.Should().BeTrue();
        seenInputs.Should().Equal(stagedFile);
        File.Exists(stagedFile).Should().BeFalse();
    }

    private sealed class CapturingLogger : ILogger
    {
        public List<string> Lines { get; } = [];

        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(
            LogLevel logLevel,
            EventId eventId,
            TState state,
            Exception? exception,
            Func<TState, Exception?, string> formatter
        ) => Lines.Add(formatter(state, exception));
    }
}
