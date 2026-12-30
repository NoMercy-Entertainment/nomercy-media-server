// -----------------------------------------------------------------------------
//  Copyright (c) 2024-present NoMercy Entertainment. All rights reserved.
//
//  This file is part of NoMercy MediaServer, source-available software (NOT open
//  source). Personal use and contributions are welcome; distribution, resale,
//  relicensing, and commercial exploitation are prohibited without explicit
//  written consent. See LICENSE for full terms. Distributed WITHOUT ANY WARRANTY.
//  SPDX-License-Identifier: LicenseRef-NoMercy-Proprietary
// -----------------------------------------------------------------------------

using FluentAssertions;
using NoMercy.Database;
using NoMercy.Database.Models.Media;
using NoMercy.Database.Models.TvShows;
using NoMercy.Database.Queries.Segments;
using NoMercy.Database.Segments;

namespace NoMercy.Tests.Database.Queries.Segments;

public sealed class AnalyzedChapterQueriesTests
{
    private const int EpisodeId = 41;
    private const int SeasonId = 42;
    private const int AnalyzedMovieId = 43;
    private const int ChapterMovieId = 44;

    [Fact]
    public async Task Analyzed_episode_files_return_the_parent_season_even_without_chapter_metadata()
    {
        using InMemoryMedia media = Seed();
        await using MediaContext context = media.CreateDbContext();

        List<AnalyzedFileChapters> rows = await context.ForAnalyzedEpisodesAsync(
            CancellationToken.None
        );

        rows.Should().Equal(new AnalyzedFileChapters(SeasonId, Chapters: null));
    }

    [Fact]
    public async Task Orphaned_video_file_returns_no_season_for_chapter_backfill()
    {
        const int missingEpisodeId = 45;
        using InMemoryMedia media = new(
            new VideoFile { EpisodeId = missingEpisodeId, Filename = "orphan.m3u8" },
            new ContentSegment
            {
                EpisodeId = missingEpisodeId,
                Source = ContentSegmentSource.Analysis,
            }
        );
        await using MediaContext context = media.CreateDbContext();

        List<AnalyzedFileChapters> rows = await context.ForAnalyzedEpisodesAsync(
            CancellationToken.None
        );

        rows.Should().Equal(new AnalyzedFileChapters(Id: null, Chapters: null));
    }

    [Fact]
    public async Task Movie_chapter_backfill_excludes_movies_with_only_chapter_segments()
    {
        using InMemoryMedia media = Seed();
        await using MediaContext context = media.CreateDbContext();

        List<AnalyzedFileChapters> rows = await context.ForAnalyzedMoviesAsync(
            CancellationToken.None
        );

        rows.Should().Equal(new AnalyzedFileChapters(AnalyzedMovieId, Chapters: null));
    }

    private static InMemoryMedia Seed() =>
        new(
            new Episode { Id = EpisodeId, SeasonId = SeasonId },
            new VideoFile { EpisodeId = EpisodeId, Filename = "episode.m3u8" },
            new VideoFile { MovieId = AnalyzedMovieId, Filename = "analyzed.m3u8" },
            new VideoFile { MovieId = ChapterMovieId, Filename = "chapters.m3u8" },
            new ContentSegment { EpisodeId = EpisodeId, Source = ContentSegmentSource.Analysis },
            new ContentSegment
            {
                MovieId = AnalyzedMovieId,
                Source = ContentSegmentSource.Analysis,
            },
            new ContentSegment { MovieId = ChapterMovieId, Source = ContentSegmentSource.Chapters }
        );
}
