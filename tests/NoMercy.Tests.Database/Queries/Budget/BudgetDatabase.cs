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

using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using NoMercy.Database;
using NoMercy.Database.Models.Libraries;
using NoMercy.Database.Models.Media;
using NoMercy.Database.Models.Movies;
using NoMercy.Database.Models.TvShows;
using NoMercy.Database.Models.Users;
using NoMercy.Database.Viewers;
using NoMercy.NmSystem.Domain;

namespace NoMercy.Tests.Database.Queries.Budget;

/// <summary>
/// A real in-memory SQLite media database in the server's global split mode, with made-up
/// titles in one library and a decoy library the caller cannot see. Every context counts into <see cref="Budget"/>.
/// </summary>
public sealed class BudgetDatabase
    : IDbContextFactory<MediaContext>,
        IDbContextFactory<ViewerMediaContext>,
        IDisposable
{
    public static readonly Guid Caller = Guid.Parse("00000000-0000-4000-8000-000000000001");
    public static readonly Ulid FilmsId = Ulid.Parse("01JZ0000000000000000000001");
    public static readonly Ulid SongsId = Ulid.Parse("01JZ0000000000000000000002");
    private static readonly Ulid DecoyId = Ulid.Parse("01JZ0000000000000000000009");

    private readonly SqliteConnection _keepAlive;
    private readonly DbContextOptions<MediaContext> _options;
    private readonly DbContextOptions<ViewerMediaContext> _viewerOptions;

    public QueryBudget Budget { get; } = new();

    /// <param name="extra">Adds rows after the default seed, which every caller keeps unchanged.</param>
    public BudgetDatabase(int movies = 3, int shows = 2, Action<MediaContext>? extra = null)
    {
        string connection =
            $"DataSource=budget-{Guid.NewGuid()};Mode=Memory;Cache=Shared;Foreign Keys=False";
        _keepAlive = new(connection);
        _keepAlive.Open();
        _options = new DbContextOptionsBuilder<MediaContext>()
            .UseSqlite(connection, o =>
                o.UseQuerySplittingBehavior(QuerySplittingBehavior.SplitQuery)
            )
            .AddInterceptors(Budget)
            .Options;
        _viewerOptions = new DbContextOptionsBuilder<ViewerMediaContext>()
            .UseSqlite(connection, o =>
                o.UseQuerySplittingBehavior(QuerySplittingBehavior.SplitQuery)
            )
            .AddInterceptors(Budget)
            .Options;

        using MediaContext seed = CreateDbContext();
        seed.Database.EnsureCreated();
        Seed(seed, movies, shows);
        extra?.Invoke(seed);
        seed.SaveChanges();
        Budget.Clear();
    }

    public MediaContext CreateDbContext() => new(_options);

    ViewerMediaContext IDbContextFactory<ViewerMediaContext>.CreateDbContext() =>
        new(_viewerOptions);

    /// <summary>The one door user queries open: the gate of <paramref name="user"/> applies to every read.</summary>
    public ViewerContexts Viewing(
        Guid? user = null,
        string? language = "en",
        string country = "US"
    ) => new(this, new Viewer(user ?? Caller, language, country));

    private static void Seed(MediaContext context, int movies, int shows)
    {
        context.Users.Add(
            new()
            {
                Id = Caller,
                Name = "Made Up",
                Email = "made-up@example.com",
                Allowed = true,
            }
        );
        context.Libraries.AddRange(
            new Library
            {
                Id = FilmsId,
                Title = "Films",
                Type = MediaTypes.MovieMediaType,
            },
            new Library
            {
                Id = DecoyId,
                Title = "Hidden",
                Type = MediaTypes.MovieMediaType,
            },
            new Library
            {
                Id = SongsId,
                Title = "Songs",
                Type = MediaTypes.MusicMediaType,
                Order = 1,
            }
        );
        context.LibraryUser.AddRange(new(FilmsId, Caller), new(SongsId, Caller));

        for (int i = 1; i <= movies; i++)
            AddMovie(context, 1000 + i, $"Film {i:D4}", FilmsId);
        AddMovie(context, 9000, "Aaa Decoy", DecoyId);

        for (int i = 1; i <= shows; i++)
        {
            int id = 2000 + i;
            context.Tvs.Add(
                new()
                {
                    Id = id,
                    Title = $"Show {i:D4}",
                    TitleSort = $"show {i:D4}",
                    Overview = $"About show {i:D4}.",
                    LibraryId = FilmsId,
                    NumberOfEpisodes = 2,
                }
            );
            context.LibraryTv.Add(new(FilmsId, id));
            context.Episodes.Add(
                new()
                {
                    Id = id * 10,
                    TvId = id,
                    SeasonNumber = 1,
                    EpisodeNumber = 1,
                    Title = "One",
                }
            );
            context.Episodes.Add(
                new()
                {
                    Id = id * 10 + 1,
                    TvId = id,
                    SeasonNumber = 1,
                    EpisodeNumber = 2,
                    Title = "Two",
                }
            );
            context.VideoFiles.Add(
                new()
                {
                    Id = Ulid.NewUlid(),
                    EpisodeId = id * 10,
                    Folder = "/s",
                    HostFolder = "/s",
                    Filename = $"s-{id}.mkv",
                    Languages = "en",
                    Quality = "1080p",
                    Share = "s",
                }
            );
            context.Images.Add(
                new()
                {
                    Id = id + 200000,
                    TvId = id,
                    Type = "logo",
                    Iso6391 = "en",
                    FilePath = $"/logo-{id}.png",
                }
            );
            context.Images.Add(
                new()
                {
                    Id = id + 250000,
                    TvId = id,
                    Type = "backdrop",
                    FilePath = $"/b-{id}.jpg",
                }
            );
        }

        context.SaveChanges();
    }

    /// <summary>A playable made-up movie in <paramref name="library"/>, with a logo and a poster image.</summary>
    public static Movie AddMovie(MediaContext context, int id, string title, Ulid library)
    {
        Movie movie = new()
        {
            Id = id,
            Title = title,
            TitleSort = title.ToLowerInvariant(),
            Overview = $"About {title}.",
            Poster = $"/p-{id}.jpg",
            Backdrop = $"/backdrop-{id}.jpg",
            LibraryId = library,
        };
        context.Movies.Add(movie);
        context.LibraryMovie.Add(new(library, id));
        context.VideoFiles.Add(
            new()
            {
                Id = Ulid.NewUlid(),
                MovieId = id,
                Folder = "/m",
                HostFolder = "/m",
                Filename = $"m-{id}.mkv",
                Languages = "en",
                Quality = "1080p",
                Share = "m",
            }
        );
        context.Images.Add(
            new()
            {
                Id = id,
                MovieId = id,
                Type = "logo",
                Iso6391 = "en",
                FilePath = $"/logo-{id}.png",
            }
        );
        context.Images.Add(
            new()
            {
                Id = id + 50000,
                MovieId = id,
                Type = "poster",
                FilePath = $"/x-{id}.jpg",
            }
        );

        return movie;
    }

    public void Dispose() => _keepAlive.Dispose();
}
