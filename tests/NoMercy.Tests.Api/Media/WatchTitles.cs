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

using Newtonsoft.Json;
using NoMercy.Database;
using NoMercy.Database.Models.Libraries;
using NoMercy.Database.Models.Media;
using NoMercy.Database.Models.Movies;
using NoMercy.Database.Models.TvShows;
using NoMercy.Database.Models.Users;
using NoMercy.Tests.Api.Infrastructure;
using Xunit;

namespace NoMercy.Tests.Api.Media;

/// <summary>
/// A movie, a show, a collection and a special with fixed ids, so an answer of /watch is the
/// same text in every run. Make it after the first client: that one creates the database.
/// </summary>
public sealed class WatchTitles : IDisposable
{
    public const int MovieId = 910001;
    public const int CollectionId = 910002;
    public const int ShowId = 910003;

    private static readonly Ulid SpecialId = Ulid.Parse("01JGSPEC000000000000000001");

    /// <summary>The name of the answer and where it comes from.</summary>
    public static readonly TheoryData<string, string> Answers = new()
    {
        { "movie", $"/api/v1/movie/{MovieId}/watch" },
        { "tv", $"/api/v1/tv/{ShowId}/watch" },
        { "collection", $"/api/v1/collection/{CollectionId}/watch" },
        { "specials", $"/api/v1/specials/{SpecialId}/watch" },
    };

    private readonly MediaContext _context = new();
    private readonly VideoFile[] _files;
    private readonly List<object> _rows;

    public WatchTitles()
    {
        VideoFile movieFile = MakeFile(
            "01JGF0RM0V1E00000000000001",
            "/Film #1 (2020)",
            "Film #1.mkv"
        );
        movieFile.MovieId = MovieId;
        VideoFile firstEpisode = MakeFile("01JGF0RSH0W000000000000001", "/Show/S01E01", "E01.mp4");
        VideoFile secondEpisode = MakeFile("01JGF0RSH0W000000000000002", "/Show/S01E02", "E02.mkv");
        VideoFile extra = MakeFile("01JGF0RSH0W000000000000003", "/Show/S00E01", "Extra.m3u8");
        _files = [movieFile, firstEpisode, secondEpisode, extra];
        _rows =
        [
            .. MakeMovieRows(),
            .. MakeShowRows(),
            .. MakeEpisodeRows(910011, 910021, "First", number: 1, firstEpisode),
            .. MakeEpisodeRows(910012, 910021, "Second", number: 2, secondEpisode),
            .. MakeEpisodeRows(910013, 910020, "Extra", number: 1, extra),
            .. _files,
            .. _files.Select(file => file.Metadata).OfType<Metadata>(),
            MakeProgress(movieFile, "movie", movieId: MovieId, showId: null),
            MakeProgress(firstEpisode, "tv", movieId: null, showId: ShowId),
        ];
        _context.AddRange(_rows);
        _context.SaveChanges();
    }

    /// <summary>Adds what a probe finds: each file is a picture of 1080p in H.264.</summary>
    public void ProbeFiles()
    {
        foreach (VideoFile file in _files)
        {
            if (file.Metadata is not { } metadata)
                continue;

            metadata._video = JsonConvert.SerializeObject(
                metadata.StoredVideos.Append(MakeProbedPicture(file.Filename))
            );
        }
        _context.SaveChanges();
    }

    public void Dispose()
    {
        _context.RemoveRange(_rows);
        _context.SaveChanges();
        _context.Dispose();
    }

    public static StoredVideo MakeProbedPicture(string fileName) =>
        new()
        {
            IsSourceFile = true,
            FileName = fileName,
            FileSize = 1_000_000_000,
            Container = "mkv",
            TotalKbps = 8000,
            Facts = new()
            {
                Codec = "H264",
                Width = 1920,
                Height = 1080,
                FrameRate = 24,
                BitDepth = 8,
                Range = "sdr",
            },
        };

    private static object[] MakeMovieRows() =>
        [
            new Movie
            {
                Id = MovieId,
                Title = "Film #1",
                TitleSort = "film 1",
                Overview = "A \"quoted\" story & more.",
                Backdrop = "/film.jpg",
                ReleaseDate = new DateTime(2020, 1, 2),
                LibraryId = NoMercyApiFactory.MovieLibraryId,
            },
            new LibraryMovie(NoMercyApiFactory.MovieLibraryId, MovieId),
            new Collection
            {
                Id = CollectionId,
                Title = "Films",
                TitleSort = "films",
                LibraryId = NoMercyApiFactory.MovieLibraryId,
                Parts = 1,
            },
            new CollectionMovie(CollectionId, MovieId),
        ];

    private static object[] MakeShowRows() =>
        [
            new Tv
            {
                Id = ShowId,
                Title = "Show",
                TitleSort = "show",
                Overview = "A show.",
                FirstAirDate = new DateTime(2021, 3, 4),
                LibraryId = NoMercyApiFactory.TvLibraryId,
            },
            new LibraryTv(NoMercyApiFactory.TvLibraryId, ShowId),
            MakeSeason(910020, number: 0),
            MakeSeason(910021, number: 1),
            new Special { Id = SpecialId, Title = "Special" },
            new SpecialItem
            {
                SpecialId = SpecialId,
                Order = 1,
                MovieId = MovieId,
            },
        ];

    private static Season MakeSeason(int id, int number) =>
        new()
        {
            Id = id,
            Title = $"Season {number}",
            SeasonNumber = number,
            TvId = ShowId,
        };

    private static object[] MakeEpisodeRows(
        int id,
        int seasonId,
        string title,
        int number,
        VideoFile file
    )
    {
        file.EpisodeId = id;
        return
        [
            new Episode
            {
                Id = id,
                Title = title,
                Overview = $"About {title}.",
                Still = "/still.jpg",
                EpisodeNumber = number,
                SeasonNumber = seasonId == 910020 ? 0 : 1,
                TvId = ShowId,
                SeasonId = seasonId,
            },
            new SpecialItem
            {
                SpecialId = SpecialId,
                Order = id,
                EpisodeId = id,
            },
        ];
    }

    private static VideoFile MakeFile(string id, string folder, string fileName) =>
        new()
        {
            Id = Ulid.Parse(id),
            Filename = $"/{fileName}",
            Folder = folder,
            HostFolder = $"/made-up{folder}",
            Duration = "00:42:00",
            Languages = """["eng","jpn"]""",
            Quality = "1080",
            Share = "share",
            Subtitles = """
                [{"language":"eng","type":"full","ext":"ass"},{"language":"dut","type":"sdh","ext":"vtt"}]
                """,
            Tracks =
            [
                new() { File = "/chapters.vtt", Kind = "chapters" },
                new() { File = "/old.webp", Kind = "sprite" },
            ],
            Metadata = MakeMetadata(folder, fileName),
        };

    private static Metadata MakeMetadata(string folder, string fileName) =>
        new()
        {
            Type = MediaType.Movie,
            Duration = "00:42:00",
            Filename = $"/{fileName}",
            Folder = folder,
            HostFolder = $"/made-up{folder}",
            Video =
            [
                new()
                {
                    Width = 1920,
                    Height = 1080,
                    Codec = "h264",
                    BitRate = 5_000_000,
                    FileName = "/video_1920x1080_SDR/video_1920x1080_SDR.m3u8",
                    FileSize = 1000,
                },
            ],
            Audio =
            [
                new()
                {
                    Language = "eng",
                    Codec = "aac",
                    Channels = 2,
                    FileName = "/audio_eng_aac/audio_eng_aac.m3u8",
                    FileSize = 100,
                },
            ],
            Subtitles =
            [
                new()
                {
                    Language = "eng",
                    Type = "full",
                    Codec = "ass",
                    FileName = "/subtitles/film.eng.full.ass",
                },
            ],
            Previews =
            [
                new()
                {
                    Width = 320,
                    Height = 180,
                    ImageFileName = "thumbs_320x180.webp",
                    ImageFileSize = 10,
                    TimeFileName = "thumbs_320x180.vtt",
                    TimeFileSize = 5,
                },
            ],
            Fonts = [new() { FileName = "/fonts/Main Font.ttf", FileSize = 20 }],
            Chapters =
            [
                new()
                {
                    Id = 1,
                    StartTime = 0,
                    EndTime = 90,
                    Title = "Opening",
                },
            ],
        };

    private static UserData MakeProgress(VideoFile file, string type, int? movieId, int? showId) =>
        new()
        {
            UserId = TestAuthHandler.DefaultUserId,
            VideoFileId = file.Id,
            Type = type,
            MovieId = movieId,
            TvId = showId,
            Time = 754,
            LastPlayedDate = "2026-01-02T03:04:05",
        };
}
