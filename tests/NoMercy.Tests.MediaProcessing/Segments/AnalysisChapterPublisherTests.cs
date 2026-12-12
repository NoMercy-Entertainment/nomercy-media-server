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

using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using NoMercy.Database.Models.Media;
using NoMercy.Database.Segments;
using NoMercy.Encoder.PostProcess;
using NoMercy.MediaProcessing.Segments;
using NoMercy.Storage;
using NoMercy.Storage.Drivers.Local;

namespace NoMercy.Tests.MediaProcessing.Segments;

[Trait("Category", "Unit")]
public sealed class AnalysisChapterPublisherTests : IDisposable
{
    private const int EpisodeId = 4001;
    private readonly string _folder = Path.Combine(
        Path.GetTempPath(),
        "nm-chapters-" + Guid.NewGuid().ToString("N")
    );
    private readonly IStorage _storage = new LocalStorage(
        new LocalStorageDriver(),
        new([], new LocalStorageDriver())
    );
    private readonly Mock<IChapterSegmentRepository> _segments = new();
    private readonly Mock<IChapterRescanQueue> _rescan = new();

    public AnalysisChapterPublisherTests()
    {
        Directory.CreateDirectory(_folder);
        _segments
            .Setup(s =>
                s.GetSegmentsAsync(
                    It.IsAny<IReadOnlyList<int>>(),
                    It.IsAny<IReadOnlyList<int>>(),
                    It.IsAny<CancellationToken>()
                )
            )
            .ReturnsAsync([
                new ContentSegment
                {
                    EpisodeId = EpisodeId,
                    SegmentType = ContentSegmentType.Credits,
                    StartSeconds = 1300,
                    EndSeconds = 1380,
                    Source = ContentSegmentSource.Analysis,
                },
            ]);
    }

    public void Dispose() => Directory.Delete(_folder, true);

    [Fact]
    public async Task PublishAsync_NoChaptersFile_WritesAMarkedFileAndQueuesTheScan()
    {
        int written = await Publisher().PublishAsync([Source()], CancellationToken.None);

        written.Should().Be(1);
        string text = await File.ReadAllTextAsync(ChaptersPath());
        ChapterFileMark.IsFromAnalysis(text).Should().BeTrue();
        text.Should().Contain("00:21:40.000 --> 00:23:00.000").And.Contain("Credits");
        _rescan.Verify(
            r =>
                r.QueueAsync(
                    It.Is<IReadOnlyList<ResolvedSegmentSource>>(l => l.Count == 1),
                    It.IsAny<CancellationToken>()
                ),
            Times.Once
        );
    }

    [Fact]
    public async Task PublishAsync_ChaptersFromTheSourceFile_AreNeverOverwritten()
    {
        const string original = "WEBVTT\n\nChapter 1\n00:00:00.000 --> 00:23:00.000\nPart A\n";
        await File.WriteAllTextAsync(ChaptersPath(), original);

        int written = await Publisher().PublishAsync([Source()], CancellationToken.None);

        written.Should().Be(0);
        (await File.ReadAllTextAsync(ChaptersPath())).Should().Be(original);
        _rescan.Verify(
            r =>
                r.QueueAsync(
                    It.IsAny<IReadOnlyList<ResolvedSegmentSource>>(),
                    It.IsAny<CancellationToken>()
                ),
            Times.Never
        );
    }

    [Theory]
    [InlineData("")]
    [InlineData("Chapter 3")]
    [InlineData("Chapter 01")]
    [InlineData("7")]
    [InlineData("00:12:30")]
    public async Task PublishAsync_AnUnmarkedFileWithOnlyUnnamedTitles_IsReplacedByTheAnalysis(
        string title
    )
    {
        await File.WriteAllTextAsync(
            ChaptersPath(),
            $"WEBVTT\n\nChapter 1\n00:00:00.000 --> 00:10:00.000\n{title}\n\nChapter 2\n00:10:00.000 --> 00:23:00.000\n{title}\n"
        );

        int written = await Publisher().PublishAsync([Source()], CancellationToken.None);

        written.Should().Be(1);
        ChapterFileMark
            .IsFromAnalysis(await File.ReadAllTextAsync(ChaptersPath()))
            .Should()
            .BeTrue();
    }

    [Fact]
    public async Task PublishAsync_AnUnmarkedFileWithAPointMarker_IsReplacedByTheAnalysis()
    {
        await File.WriteAllTextAsync(
            ChaptersPath(),
            "WEBVTT\n\nChapter 1\n00:00:00.000 --> 00:00:00.000\nPart A\n\nChapter 2\n00:10:00.000 --> 00:23:00.000\nPart B\n"
        );

        int written = await Publisher().PublishAsync([Source()], CancellationToken.None);

        written.Should().Be(1);
    }

    [Fact]
    public async Task PublishAsync_TheSameAnalysisTwice_WritesNothingTheSecondTime()
    {
        await Publisher().PublishAsync([Source()], CancellationToken.None);

        int written = await Publisher().PublishAsync([Source()], CancellationToken.None);

        written.Should().Be(0);
    }

    [Fact]
    public async Task PublishAsync_Titles_AreOnlyTheAnalysisVocabulary()
    {
        await Publisher().PublishAsync([Source()], CancellationToken.None);

        string[] vocabulary =
        [
            AnalysisChapters.IntroTitle,
            AnalysisChapters.RecapTitle,
            AnalysisChapters.OutroTitle,
            AnalysisChapters.CreditsTitle,
            AnalysisChapters.ColdOpenTitle,
            AnalysisChapters.AfterCreditsTitle,
            AnalysisChapters.EpisodeTitle,
            AnalysisChapters.MovieTitle,
        ];
        vocabulary
            .Should()
            .Equal(
                "Intro",
                "Recap",
                "Outro",
                "Credits",
                "Cold open",
                "After credits",
                "Episode",
                "Movie"
            );
        string[] titles =
        [
            .. (await File.ReadAllLinesAsync(ChaptersPath()))
                .Where(l => l.Length > 0 && !l.Contains("-->") && !l.StartsWith("NOTE"))
                .Where(l => l != "WEBVTT" && !l.StartsWith("Chapter ")),
        ];
        titles.Should().OnlyContain(t => vocabulary.Contains(t));
    }

    [Fact]
    public async Task PublishAsync_AFileMarkedFromAnalysis_IsRewrittenByTheNextAnalysis()
    {
        await Publisher().PublishAsync([Source()], CancellationToken.None);
        _segments
            .Setup(s =>
                s.GetSegmentsAsync(
                    It.IsAny<IReadOnlyList<int>>(),
                    It.IsAny<IReadOnlyList<int>>(),
                    It.IsAny<CancellationToken>()
                )
            )
            .ReturnsAsync([
                new ContentSegment
                {
                    EpisodeId = EpisodeId,
                    SegmentType = ContentSegmentType.Credits,
                    StartSeconds = 1200,
                    EndSeconds = 1380,
                    Source = ContentSegmentSource.Analysis,
                },
            ]);

        int written = await Publisher().PublishAsync([Source()], CancellationToken.None);

        written.Should().Be(1);
        (await File.ReadAllTextAsync(ChaptersPath()))
            .Should()
            .Contain("00:20:00.000 --> 00:23:00.000");
    }

    [Fact]
    public async Task PublishSeasonAsync_WritesTheFile_AndQueuesNoScan()
    {
        Mock<ISegmentSourceResolver> resolver = new();
        resolver
            .Setup(r => r.ResolveSeasonAsync(7, It.IsAny<CancellationToken>()))
            .ReturnsAsync([Source()]);
        AnalysisChapterPublisher publisher = new(
            resolver.Object,
            _segments.Object,
            storage => new ChapterWriter(storage),
            _rescan.Object,
            NullLogger<AnalysisChapterPublisher>.Instance
        );

        int written = await publisher.PublishSeasonAsync(7, CancellationToken.None);

        written.Should().Be(1);
        ChapterFileMark
            .IsFromAnalysis(await File.ReadAllTextAsync(ChaptersPath()))
            .Should()
            .BeTrue();
        _rescan.Verify(
            r =>
                r.QueueAsync(
                    It.IsAny<IReadOnlyList<ResolvedSegmentSource>>(),
                    It.IsAny<CancellationToken>()
                ),
            Times.Never
        );
    }

    private string ChaptersPath() => Path.Combine(_folder, "chapters.vtt");

    private ResolvedSegmentSource Source() =>
        new(EpisodeId, null, new(_storage, "unused", 0, "unused"))
        {
            ItemFolder = _folder,
            DurationSeconds = 1380,
        };

    private AnalysisChapterPublisher Publisher() =>
        new(
            Mock.Of<ISegmentSourceResolver>(),
            _segments.Object,
            storage => new ChapterWriter(storage),
            _rescan.Object,
            NullLogger<AnalysisChapterPublisher>.Instance
        );
}
