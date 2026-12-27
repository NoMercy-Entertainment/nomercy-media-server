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

using FluentAssertions;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Moq;
using NoMercy.Data.Plugins;
using NoMercy.Database;
using NoMercy.Database.Models.Libraries;
using NoMercy.Database.Models.Media;
using NoMercy.Database.Models.Movies;
using NoMercy.Database.Models.TvShows;
using NoMercy.PluginSdk.Abstractions;

namespace NoMercy.Tests.Repositories.Plugins;

/// <summary>What a plugin is told about the files of a show and of a film.</summary>
[Trait("Category", "Unit")]
public sealed class PluginLibraryQueryFilesTests : IDisposable
{
    private const int ShowId = 1;
    private const int EpisodeId = 100;
    private const int FilmId = 10;
    private const int FilmWithoutFileId = 11;

    private readonly SqliteConnection _connection;
    private readonly DbContextOptions<MediaContext> _options;

    public PluginLibraryQueryFilesTests()
    {
        _connection = new("Data Source=:memory:");
        _connection.Open();
        _options = new DbContextOptionsBuilder<MediaContext>().UseSqlite(_connection).Options;

        using MediaContext context = new(_options);
        context.Database.EnsureCreated();

        using SqliteCommand relax = _connection.CreateCommand();
        relax.CommandText = "PRAGMA foreign_keys = OFF;";
        relax.ExecuteNonQuery();

        Ulid library = Ulid.NewUlid();
        context.Libraries.Add(new Library { Id = library, Title = "Everything" });
        context.Tvs.Add(
            new Tv
            {
                Id = ShowId,
                Title = "Show",
                TitleSort = "show",
                LibraryId = library,
            }
        );
        context.Episodes.Add(
            new Episode
            {
                Id = EpisodeId,
                TvId = ShowId,
                SeasonNumber = 1,
                EpisodeNumber = 2,
            }
        );
        context.Movies.AddRange(
            new Movie
            {
                Id = FilmId,
                Title = "Film",
                LibraryId = library,
                ReleaseDate = new DateTime(2020, 10, 9),
            },
            new Movie
            {
                Id = FilmWithoutFileId,
                Title = "Announced",
                LibraryId = library,
            }
        );
        context.VideoFiles.AddRange(
            new VideoFile
            {
                EpisodeId = EpisodeId,
                HostFolder = "Libraries/Shows/Show.(2020)/Show.S01E02",
                Folder = "/Show.(2020)/Show.S01E02",
                Filename = "/Show.S01E02.m3u8",
                Quality = "1920",
            },
            new VideoFile
            {
                MovieId = FilmId,
                HostFolder = "Libraries/Films/Film.(2020)",
                Folder = "/Film.(2020)",
                Filename = "/Film.(2020).m3u8",
                Quality = "3840",
            }
        );
        context.SaveChanges();
    }

    public void Dispose() => _connection.Dispose();

    [Fact]
    public async Task A_show_file_names_its_folder_once()
    {
        IReadOnlyList<PluginLibraryFile> files = await Query().GetShowFilesAsync(ShowId);

        files
            .Should()
            .Equal(
                new PluginLibraryFile(
                    ShowId,
                    1,
                    2,
                    "Libraries/Shows/Show.(2020)/Show.S01E02/Show.S01E02.m3u8",
                    "1920"
                )
            );
    }

    [Fact]
    public async Task A_film_answers_its_own_files_with_path_and_quality()
    {
        IPluginLibraryQuery query = Query();

        IReadOnlyList<PluginLibraryMovieFile> files = await query.GetMovieFilesAsync(FilmId);

        files
            .Should()
            .Equal(
                new PluginLibraryMovieFile(
                    FilmId,
                    "Libraries/Films/Film.(2020)/Film.(2020).m3u8",
                    "3840"
                )
            );
    }

    [Fact]
    public async Task A_film_without_a_file_answers_none()
    {
        IPluginLibraryQuery query = Query();

        (await query.GetMovieFilesAsync(FilmWithoutFileId)).Should().BeEmpty();
    }

    [Fact]
    public async Task A_film_says_the_day_it_came_out_or_that_the_server_does_not_know()
    {
        IReadOnlyList<PluginLibraryMovie> films = await Query().GetMoviesAsync();

        films.Single(film => film.Id == FilmId).ReleaseDate.Should().Be(new DateTime(2020, 10, 9));
        films.Single(film => film.Id == FilmWithoutFileId).ReleaseDate.Should().BeNull();
    }

    private PluginLibraryQuery Query()
    {
        Mock<IDbContextFactory<MediaContext>> factory = new();
        factory
            .Setup(contexts => contexts.CreateDbContextAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(() => new(_options));

        return new(factory.Object, new PluginLibraryProjection(factory.Object));
    }
}
