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
using NoMercy.Database.Models.Movies;
using NoMercy.Database.Models.TvShows;
using NoMercy.Database.Queries.Segments;
using NoMercy.Tests.Database.Queries.Budget;

namespace NoMercy.Tests.Database.Queries.Segments;

public sealed class SegmentSourceQueriesTests
{
    private const int ShowId = 111;
    private const int SeasonId = 112;
    private const int FirstEpisodeId = 114;
    private const int SecondEpisodeId = 113;
    private const int MovieId = 115;
    private const string ShowLanguage = "ja";
    private const string MovieLanguage = "fr";

    [Fact]
    public async Task Season_language_comes_from_its_parent_show()
    {
        using BudgetDatabase media = Media();
        await using MediaContext context = media.CreateDbContext();

        string? language = await SegmentSourceQueries.SeasonLanguageAsync(
            context,
            SeasonId,
            CancellationToken.None
        );

        language.Should().Be(ShowLanguage);
        media.Budget.Commands.Should().ContainSingle();
    }

    [Fact]
    public async Task Season_episode_ids_follow_episode_numbers()
    {
        using BudgetDatabase media = Media();
        await using MediaContext context = media.CreateDbContext();

        List<int> ids = await SegmentSourceQueries.OrderedEpisodeIdsAsync(
            context,
            SeasonId,
            CancellationToken.None
        );

        ids.Should().Equal(FirstEpisodeId, SecondEpisodeId);
        media.Budget.Commands.Should().ContainSingle();
    }

    [Fact]
    public async Task Movie_language_comes_from_the_requested_movie()
    {
        using BudgetDatabase media = Media();
        await using MediaContext context = media.CreateDbContext();

        string? language = await SegmentSourceQueries.MovieLanguageAsync(
            context,
            MovieId,
            CancellationToken.None
        );

        language.Should().Be(MovieLanguage);
        media.Budget.Commands.Should().ContainSingle();
    }

    [Fact]
    public async Task Only_episodes_with_a_video_file_have_an_encoded_season()
    {
        using BudgetDatabase media = Media();
        await using MediaContext context = media.CreateDbContext();

        int? encoded = await SegmentAnalysisQueries.FindEncodedEpisodeSeasonAsync(
            context,
            FirstEpisodeId,
            CancellationToken.None
        );
        int? unencoded = await SegmentAnalysisQueries.FindEncodedEpisodeSeasonAsync(
            context,
            SecondEpisodeId + 10,
            CancellationToken.None
        );

        encoded.Should().Be(SeasonId);
        unencoded.Should().BeNull();
    }

    [Fact]
    public async Task Only_movies_with_a_video_file_have_an_encoded_title()
    {
        using BudgetDatabase media = Media();
        await using MediaContext context = media.CreateDbContext();

        string? title = await SegmentAnalysisQueries.FindEncodedMovieTitleAsync(
            context,
            MovieId,
            CancellationToken.None
        );
        string? unencoded = await SegmentAnalysisQueries.FindEncodedMovieTitleAsync(
            context,
            MovieId + 10,
            CancellationToken.None
        );

        title.Should().Be("Example film");
        unencoded.Should().BeNull();
    }

    [Fact]
    public async Task Season_title_batch_uses_show_title_and_season_number()
    {
        using BudgetDatabase media = Media();
        await using MediaContext context = media.CreateDbContext();

        Dictionary<int, string> titles = await SegmentAnalysisQueries.SeasonTitlesAsync(
            context,
            [SeasonId, SeasonId + 100],
            CancellationToken.None
        );

        titles
            .Should()
            .ContainSingle()
            .Which.Should()
            .Be(new KeyValuePair<int, string>(SeasonId, "Example show, season 2"));
        media.Budget.Commands.Should().ContainSingle();
    }

    [Fact]
    public async Task Episode_files_return_every_rendition_for_requested_ids_in_one_query()
    {
        using BudgetDatabase media = Media();
        await using MediaContext context = media.CreateDbContext();

        List<SegmentSourceFile> files = await SegmentSourceQueries.EpisodeFilesAsync(
            context,
            [FirstEpisodeId, FirstEpisodeId, SecondEpisodeId],
            CancellationToken.None
        );

        files
            .Select(file => file.Filename)
            .Should()
            .BeEquivalentTo(["first.m3u8", "first-alt.m3u8", "second.m3u8"]);
        files.Should().OnlyContain(file => file.MovieId == null && file.HostFolder == "/example");
        media.Budget.Commands.Should().ContainSingle();
    }

    [Fact]
    public async Task Movie_files_preserve_the_storage_and_playback_fields()
    {
        using BudgetDatabase media = Media();
        await using MediaContext context = media.CreateDbContext();

        List<SegmentSourceFile> files = await SegmentSourceQueries.MovieFilesAsync(
            context,
            MovieId,
            CancellationToken.None
        );

        SegmentSourceFile file = files.Should().ContainSingle().Which;
        file.MovieId.Should().Be(MovieId);
        file.EpisodeId.Should().BeNull();
        file.HostFolder.Should().Be("/example");
        file.Filename.Should().Be("movie.m3u8");
        file.Share.Should().Be(BudgetDatabase.FilmsId.ToString());
        file.Languages.Should().Be("[\"fr\"]");
        file.Duration.Should().Be("00:05:00");
        media.Budget.Commands.Should().ContainSingle();
    }

    [Fact]
    public async Task Audio_tracks_return_only_requested_files_in_one_query()
    {
        Ulid firstFile = Ulid.NewUlid();
        Ulid secondFile = Ulid.NewUlid();
        VideoFileAudioTrack primary = new()
        {
            VideoFileId = firstFile,
            Language = "en",
            IsDefault = true,
        };
        VideoFileAudioTrack secondary = new() { VideoFileId = secondFile, Language = "fr" };
        using BudgetDatabase media = MediaWithTracks(primary, secondary);
        await using MediaContext context = media.CreateDbContext();

        List<SegmentSourceTrack> tracks = await SegmentSourceQueries.AudioTracksAsync(
            context,
            [firstFile, secondFile],
            CancellationToken.None
        );

        tracks
            .Select(track => (track.VideoFileId, track.Id, track.Language, track.IsDefault))
            .Should()
            .BeEquivalentTo([
                (firstFile, primary.Id, "en", true),
                (secondFile, secondary.Id, "fr", false),
            ]);
        media.Budget.Commands.Should().ContainSingle();
    }

    private static BudgetDatabase MediaWithTracks(
        VideoFileAudioTrack primary,
        VideoFileAudioTrack secondary
    ) =>
        new(extra: context =>
            context.AddRange(
                primary,
                secondary,
                new VideoFileAudioTrack { VideoFileId = Ulid.NewUlid(), Language = "ja" }
            )
        );

    private static BudgetDatabase Media() => new(movies: 0, shows: 0, extra: Seed);

    private static void Seed(MediaContext context)
    {
        context.AddRange(
            new Tv
            {
                Id = ShowId,
                Title = "Example show",
                OriginalLanguage = ShowLanguage,
            },
            new Season
            {
                Id = SeasonId,
                TvId = ShowId,
                SeasonNumber = 2,
            },
            new Episode
            {
                Id = FirstEpisodeId,
                TvId = ShowId,
                SeasonId = SeasonId,
                EpisodeNumber = 1,
            },
            new Episode
            {
                Id = SecondEpisodeId,
                TvId = ShowId,
                SeasonId = SeasonId,
                EpisodeNumber = 2,
            },
            new Movie
            {
                Id = MovieId,
                Title = "Example film",
                OriginalLanguage = MovieLanguage,
            },
            new Episode
            {
                Id = SecondEpisodeId + 10,
                TvId = ShowId,
                SeasonId = SeasonId + 1,
            },
            new Movie { Id = MovieId + 10, Title = "Not yet encoded" }
        );
        context.VideoFiles.AddRange(
            SourceFile("first.m3u8", episodeId: FirstEpisodeId),
            SourceFile("first-alt.m3u8", episodeId: FirstEpisodeId),
            SourceFile("second.m3u8", episodeId: SecondEpisodeId),
            SourceFile("movie.m3u8", movieId: MovieId)
        );
    }

    private static VideoFile SourceFile(
        string filename,
        int? episodeId = null,
        int? movieId = null
    ) =>
        new()
        {
            EpisodeId = episodeId,
            MovieId = movieId,
            Filename = filename,
            Share = BudgetDatabase.FilmsId.ToString(),
            HostFolder = "/example",
            Languages = "[\"fr\"]",
            Duration = "00:05:00",
        };
}
