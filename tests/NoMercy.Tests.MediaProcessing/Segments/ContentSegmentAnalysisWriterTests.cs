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

using NoMercy.Data.Services.SegmentAnalysis;
using NoMercy.Database;
using NoMercy.Database.Models.Media;
using NoMercy.Database.Queries.Segments;
using NoMercy.Database.Segments;
using NoMercy.MediaProcessing.Segments;
using NoMercy.Tests.Database.Queries;

namespace NoMercy.Tests.MediaProcessing.Segments;

/// <summary>
/// The analysis writes under the one precedence order of #503
/// (ContentSegmentPrecedence + the shared apply step): it outranks chapters
/// chosen by length and the older detector, and loses to manual rows, chapter
/// titles and imports.
/// </summary>
[Trait("Category", "Unit")]
public class ContentSegmentAnalysisWriterTests
{
    private readonly List<ContentSegment> _existing = [];
    private List<ContentSegment> _written = [];
    private List<ContentSegment> _removed = [];

    [Fact]
    public async Task AnalysisOutranksChaptersByLength()
    {
        ContentSegment length = Existing(
            ContentSegmentSource.Chapters,
            ContentSegmentType.Intro,
            ContentSegmentPrecedence.ChapterLengthConfidence
        );

        await Write([Item(1)]);

        _removed.Should().Contain(length);
        _written
            .Should()
            .Contain(r =>
                r.EpisodeId == 1
                && r.SegmentType == ContentSegmentType.Intro
                && r.Source == "analysis"
            );
    }

    [Fact]
    public async Task AnalysisLosesToChaptersByTitle()
    {
        ContentSegment title = Existing(
            ContentSegmentSource.Chapters,
            ContentSegmentType.Outro,
            ContentSegmentPrecedence.ChapterTitleConfidence
        );

        await Write([Item(1)]);

        _removed.Should().NotContain(title);
        _written
            .Should()
            .NotContain(
                r => r.SegmentType == ContentSegmentType.Credits,
                "credits and outro are one kind"
            );
        _written.Should().Contain(r => r.SegmentType == ContentSegmentType.Intro);
    }

    [Fact]
    public async Task AnalysisLosesToImport()
    {
        ContentSegment import = Existing(
            ContentSegmentSource.Import,
            ContentSegmentType.Intro,
            1.0
        );

        await Write([Item(1)]);

        _removed.Should().NotContain(import);
        _written.Should().NotContain(r => r.SegmentType == ContentSegmentType.Intro);
    }

    [Fact]
    public async Task AnalysisLosesToManual()
    {
        ContentSegment manual = Existing(
            ContentSegmentSource.Manual,
            ContentSegmentType.Intro,
            1.0
        );

        await Write([Item(1)]);

        _removed.Should().NotContain(manual);
        _written.Should().NotContain(r => r.SegmentType == ContentSegmentType.Intro);
        _written.Should().Contain(r => r.SegmentType == ContentSegmentType.Credits);
    }

    [Fact]
    public async Task AnalysisReplacesTheOlderDetectorRow()
    {
        ContentSegment detector = Existing(
            ContentSegmentSource.Detector,
            ContentSegmentType.Outro,
            0.8
        );

        await Write([Item(1)]);

        _removed.Should().Contain(detector, "the newest automatic result wins a tie");
        _written.Should().Contain(r => r.SegmentType == ContentSegmentType.Credits);
    }

    [Fact]
    public async Task Season_ReplacesItsEarlierAnalysisRows()
    {
        ContentSegment old = Existing(ContentSegmentSource.Analysis, ContentSegmentType.Intro, 0.9);

        await Write([Item(1), Item(2)]);

        _removed.Should().Equal(old);
        _written.Should().HaveCount(4);
        _written!
            .Where(r => r.SegmentType == ContentSegmentType.Credits)
            .Should()
            .AllSatisfy(r => r.ContentEndSeconds.Should().Be(1377.27));
    }

    [Fact]
    public async Task Movie_IsWrittenThroughTheSameApplyStep()
    {
        await Write([new AnalysedItem(null, 129, SegmentAnswers.Episode())]);

        _written
            .Should()
            .HaveCount(2)
            .And.OnlyContain(r => r.MovieId == 129 && r.Source == "analysis");
    }

    private async Task Write(IReadOnlyList<AnalysedItem> items)
    {
        using InMemoryMedia media = new([.. _existing.Cast<object>()]);
        ContentSegmentAnalysisWriter writer = new(
            new SegmentQueries(media),
            new SegmentEdits(media),
            new SegmentAnalysisLocks()
        );

        await writer.WriteAsync(items, CancellationToken.None);

        using MediaContext check = media.CreateDbContext();
        List<ContentSegment> stored = [.. check.ContentSegments];
        HashSet<Ulid> existingIds = [.. _existing.Select(s => s.Id)];
        HashSet<Ulid> storedIds = [.. stored.Select(s => s.Id)];
        _written = [.. stored.Where(s => !existingIds.Contains(s.Id))];
        _removed = [.. _existing.Where(s => !storedIds.Contains(s.Id))];
    }

    private ContentSegment Existing(string source, ContentSegmentType type, double confidence)
    {
        ContentSegment row = new()
        {
            Id = Ulid.NewUlid(),
            EpisodeId = 1,
            SegmentType = type,
            Source = source,
            Confidence = confidence,
            StartSeconds = 10,
            EndSeconds = 40,
        };
        _existing.Add(row);
        return row;
    }

    private static AnalysedItem Item(int episodeId) =>
        new(episodeId, null, SegmentAnswers.Episode(episodeId.ToString()));
}
