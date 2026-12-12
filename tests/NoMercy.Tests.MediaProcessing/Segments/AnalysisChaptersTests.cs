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

using NoMercy.Database.Models.Media;
using NoMercy.Database.Segments;
using NoMercy.Encoder.Analysis;
using NoMercy.MediaProcessing.Segments;

namespace NoMercy.Tests.MediaProcessing.Segments;

[Trait("Category", "Unit")]
public class AnalysisChaptersTests
{
    [Fact]
    public void Build_IntroAfterAColdOpen_CoversTheWholeEpisodeWithoutAGap()
    {
        List<ChapterInfo> chapters = AnalysisChapters.Build(
            1380.21,
            [
                Segment(ContentSegmentType.Credits, 1281.64, 1361.08),
                Segment(ContentSegmentType.Intro, 90, 170),
            ],
            false
        );

        Titles(chapters)
            .Should()
            .Equal("Cold open", "Intro", "Episode", "Credits", "After credits");
        chapters[0].Start.Should().Be(TimeSpan.Zero);
        chapters[^1].End.Should().Be(TimeSpan.FromSeconds(1380.21));
        for (int i = 1; i < chapters.Count; i++)
            chapters[i].Start.Should().Be(chapters[i - 1].End);
    }

    [Fact]
    public void Build_IntroAtZeroAndCreditsToTheEnd_HasNoOpeningOrClosingPart()
    {
        List<ChapterInfo> chapters = AnalysisChapters.Build(
            1380,
            [
                Segment(ContentSegmentType.Intro, 0, 82.5),
                Segment(ContentSegmentType.Credits, 1281, 1380),
            ],
            false
        );

        Titles(chapters).Should().Equal("Intro", "Episode", "Credits");
        chapters[1].Start.TotalSeconds.Should().Be(82.5);
        chapters[1].End.TotalSeconds.Should().Be(1281);
    }

    [Fact]
    public void Build_AMovieWithOnlyCredits_NamesTheMainPartMovie()
    {
        List<ChapterInfo> chapters = AnalysisChapters.Build(
            6000,
            [Segment(ContentSegmentType.Credits, 5700, 6000)],
            true
        );

        Titles(chapters).Should().Equal("Movie", "Credits");
    }

    [Fact]
    public void Build_NoSegments_ReturnsNoChapters() =>
        AnalysisChapters.Build(1380, [], false).Should().BeEmpty();

    [Fact]
    public void Build_ASegmentPastTheEndAndASubSecondGap_StaysGapFreeInsideTheDuration()
    {
        List<ChapterInfo> chapters = AnalysisChapters.Build(
            1000,
            [
                Segment(ContentSegmentType.Intro, 0, 80),
                Segment(ContentSegmentType.Credits, 80.4, 1200),
            ],
            false
        );

        Titles(chapters).Should().Equal("Intro", "Credits");
        chapters[0].End.Should().Be(chapters[1].Start);
        chapters[1].End.TotalSeconds.Should().Be(1000);
    }

    private static IEnumerable<string?> Titles(List<ChapterInfo> chapters) =>
        chapters.Select(c => c.Title);

    private static ContentSegment Segment(ContentSegmentType type, double start, double end) =>
        new()
        {
            SegmentType = type,
            StartSeconds = start,
            EndSeconds = end,
            Source = ContentSegmentSource.Analysis,
        };
}
