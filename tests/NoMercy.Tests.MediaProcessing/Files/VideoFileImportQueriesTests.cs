// -----------------------------------------------------------------------------
//  Copyright (c) 2024-present NoMercy Entertainment. All rights reserved.
//
//  This file is part of NoMercy MediaServer, source-available software (NOT open
//  source). Personal use and contributions are welcome; distribution, resale,
//  relicensing, and commercial exploitation are prohibited without explicit
//  written consent. See LICENSE for full terms. Distributed WITHOUT ANY WARRANTY.
//  SPDX-License-Identifier: LicenseRef-NoMercy-Proprietary
// -----------------------------------------------------------------------------

using Microsoft.EntityFrameworkCore;
using NoMercy.Database;
using NoMercy.Database.Models.Media;
using NoMercy.Database.Models.Movies;
using NoMercy.Database.Models.TvShows;
using NoMercy.Database.Queries.VideoFiles;
using NoMercy.MediaProcessing.Files;
using NoMercy.Storage.Drivers.Local;
using NoMercy.Tests.Database.Queries;

namespace NoMercy.Tests.MediaProcessing.Files;

public sealed class VideoFileImportQueriesTests
{
    private const int MovieId = 42;
    private const string HostFolder = "/queue/example";
    private const string FileName = "/example.mkv";

    private static InMemoryMedia TitleExamples() =>
        new(
            new Movie
            {
                Id = MovieId,
                Title = "Main title",
                OriginalTitle = "Original title",
            },
            new AlternativeTitle
            {
                MovieId = MovieId,
                Title = "Also known as",
                Iso31661 = "US",
            },
            new Translation
            {
                MovieId = MovieId,
                Title = "Translated title",
                Iso6391 = "en",
                Iso31661 = "GB",
            },
            new AlternativeTitle
            {
                TvId = MovieId,
                Title = "Unrelated show",
                Iso31661 = "US",
            }
        );

    [Fact]
    public async Task Known_movie_titles_include_alternatives_translations_and_the_original_title()
    {
        using InMemoryMedia media = TitleExamples();
        await using MediaContext context = media.CreateDbContext();

        List<string> titles = await VideoFileImportQueries.GetOtherKnownTitlesAsync(
            context,
            MovieId,
            isMovie: true
        );

        titles.Should().Equal("Also known as", "Translated title", "Original title");
        context.ChangeTracker.Entries().Should().BeEmpty();
    }

    private static InMemoryMedia ReclaimExamples(Tv show)
    {
        Episode episode = new()
        {
            Id = 16,
            TvId = show.Id,
            SeasonNumber = 2,
            EpisodeNumber = 3,
        };
        return new(
            show,
            episode,
            new VideoFile
            {
                HostFolder = HostFolder,
                Filename = FileName,
                EpisodeId = episode.Id,
            },
            new VideoFile { HostFolder = "/queue/unowned", Filename = "/unowned.mkv" }
        );
    }

    [Fact]
    public async Task Reclaim_read_keeps_unowned_files_and_the_optional_title_fields()
    {
        Tv show = new()
        {
            Id = 15,
            Title = "Example show",
            MediaType = "tv",
        };
        using InMemoryMedia media = ReclaimExamples(show);
        await using MediaContext context = media.CreateDbContext();

        List<VideoFileScanRow> rows = await VideoFileReclaimQueries.ListFilesWithTitlesAsync(
            context,
            CancellationToken.None
        );

        VideoFileScanRow owned = rows.Single(row => row.Filename == FileName);
        owned.ShowTitle.Should().Be(show.Title);
        owned.SeasonNumber.Should().Be(2);
        owned.EpisodeNumber.Should().Be(3);
        rows.Single(row => row.Filename != FileName).EpisodeNumber.Should().BeNull();
    }

    [Fact]
    public async Task Updating_video_subtitles_only_touches_the_selected_file()
    {
        VideoFile video = new()
        {
            HostFolder = HostFolder,
            Filename = FileName,
            MovieId = MovieId,
        };
        VideoFile other = new()
        {
            HostFolder = HostFolder,
            Filename = "/other.mkv",
            MovieId = MovieId,
        };
        using InMemoryMedia media = new(video, other);
        await using MediaContext context = media.CreateDbContext();

        int touched = await VideoFileImportEdits.UpdateVideoFileSubtitlesAsync(
            context,
            video.Id,
            "[]"
        );

        touched.Should().Be(1);
        (await context.VideoFiles.AsNoTracking().SingleAsync(row => row.Id == video.Id))
            .Subtitles.Should()
            .Be("[]");
        (await context.VideoFiles.AsNoTracking().SingleAsync(row => row.Id == other.Id))
            .Subtitles.Should()
            .BeNull();
    }

    [Fact]
    public async Task Empty_shares_skip_cleanup_before_reading_uninitialized_keys()
    {
        VideoFile video = new()
        {
            HostFolder = HostFolder,
            Filename = FileName,
            MovieId = MovieId,
        };
        using InMemoryMedia media = new(video);
        await using MediaContext context = media.CreateDbContext();
        FileRepository repository = new(context, new LocalStorageDriver());
        HashSet<RecordedVideoFileLocation>[] uninitialized = new HashSet<RecordedVideoFileLocation>[
            1
        ];

        await repository.DeleteStaleVideoFilesAndMetadataByMovieIdAsync(
            MovieId,
            [],
            uninitialized[0]
        );
        await repository.DeleteStaleVideoFilesAndMetadataByTvIdAsync(MovieId, [], uninitialized[0]);

        (await context.VideoFiles.AsNoTracking().SingleAsync()).Id.Should().Be(video.Id);
    }

    [Fact]
    public async Task Stale_file_cleanup_honors_the_callers_path_comparer()
    {
        const string share = "example-share";
        VideoFile video = new()
        {
            Share = share,
            HostFolder = HostFolder,
            Filename = FileName,
            MovieId = MovieId,
        };
        using InMemoryMedia media = new(video);
        await using MediaContext context = media.CreateDbContext();
        FileRepository repository = new(context, new LocalStorageDriver());
        StringComparer comparer = StringComparer.OrdinalIgnoreCase;
        IEqualityComparer<RecordedVideoFileLocation> byFileName =
            EqualityComparer<RecordedVideoFileLocation>.Create(
                (left, right) => comparer.Equals(left?.Filename, right?.Filename),
                row => comparer.GetHashCode(row.Filename)
            );
        HashSet<RecordedVideoFileLocation> stored = new(byFileName)
        {
            new(share, HostFolder, FileName.ToUpperInvariant()),
        };

        await repository.DeleteStaleVideoFilesAndMetadataByMovieIdAsync(MovieId, [share], stored);

        (await context.VideoFiles.SingleAsync()).Id.Should().Be(video.Id);
    }
}
