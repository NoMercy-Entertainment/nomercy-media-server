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

using NoMercy.Database;
using NoMercy.Database.Models.Common;
using NoMercy.Database.Models.Libraries;
using NoMercy.Database.Models.Media;
using NoMercy.Database.Models.Movies;
using NoMercy.Database.Models.People;
using NoMercy.Database.Models.Playlists;
using NoMercy.Database.Models.TvShows;
using NoMercy.Tests.Database.Queries.Budget;

namespace NoMercy.Tests.Pages.Media;

/// <summary>Made-up titles that hold every row of the current info page.</summary>
internal static class InfoBaselineCatalog
{
    public const int FullFilmId = 601;
    public const int OfflineFilmId = 602;
    public const int BareFilmId = 603;
    public const int StartedFilmId = 604;
    public const int FinishedFilmId = 605;
    public const int UnofferedFilmId = 606;
    public const int ShowId = 2001;
    public const int Episodes = 24;
    public const int OfflineMinutes = 138;
    public const int TvdbId = 2001001;
    public const string PictureColor = "#445566";

    public static readonly Guid WeekendId = Guid.Parse("00000000-0000-4000-8000-0000000006a1");
    public static readonly Guid FridayId = Guid.Parse("00000000-0000-4000-8000-0000000006a2");
    public static readonly Guid Bare = Guid.Parse("00000000-0000-4000-8000-000000000066");

    public static readonly BudgetDatabase Catalog = new(movies: 0, shows: 1, extra: Seed);

    private static void Seed(MediaContext context)
    {
        Movie full = BudgetDatabase.AddMovie(
            context,
            FullFilmId,
            "Full Film",
            BudgetDatabase.FilmsId
        );
        full.ImdbId = "tt0000601";
        AddMovieWithoutAFile(context, OfflineFilmId, "Offline Film");
        AddMovieWithoutAFile(context, UnofferedFilmId, "Unoffered Film");
        SeedWatchedFilms(context);
        BudgetDatabase.AddMovie(context, BareFilmId, "Bare Film", BudgetDatabase.FilmsId);
        context.Images.Remove(context.Images.Local.First(image => image.Id == BareFilmId + 50000));
        context.Images.Remove(context.Images.Local.First(image => image.Id == BareFilmId));

        Tv show = context.Tvs.Local.First(row => row.Id == ShowId);
        show.NumberOfEpisodes = Episodes;
        show.ImdbId = "tt0002001";
        show.TvdbId = TvdbId;

        SeedPeople(context);
        SeedExtras(context);
        SeedProviders(context);
        context.LibraryUser.Add(new(BudgetDatabase.FilmsId, Bare));
    }

    private static void AddMovieWithoutAFile(MediaContext context, int id, string title)
    {
        BudgetDatabase.AddMovie(context, id, title, BudgetDatabase.FilmsId).Duration =
            OfflineMinutes;
        context.VideoFiles.Remove(context.VideoFiles.Local.First(file => file.MovieId == id));
    }

    // Two hours long: ten minutes in leaves 110 minutes; seven seconds from the end is finished.
    private static void SeedWatchedFilms(MediaContext context)
    {
        SeedWatchedFilm(context, StartedFilmId, 600);
        SeedWatchedFilm(context, FinishedFilmId, 7193);
    }

    private static void SeedWatchedFilm(MediaContext context, int id, int time)
    {
        BudgetDatabase.AddMovie(context, id, "Watched Film", BudgetDatabase.FilmsId);
        VideoFile file = context.VideoFiles.Local.First(row => row.MovieId == id);
        file.Duration = "02:00:00";
        context.UserData.Add(
            new()
            {
                MovieId = id,
                VideoFileId = file.Id,
                UserId = BudgetDatabase.Caller,
                Time = time,
                LastPlayedDate = "2026-12-01T10:00:00Z",
                Type = "movie",
            }
        );
    }

    private static void SeedPeople(MediaContext context) =>
        context.AddRange(
            new Person { Id = 7601, Name = "Dana Director" },
            new Person { Id = 7602, Name = "Wes Writer" },
            new Person { Id = 7603, Name = "Bo Both" },
            new Job
            {
                Id = 1,
                Task = "Director",
                Order = 1,
                CreditId = "j1",
            },
            new Job
            {
                Id = 2,
                Task = "Writer",
                Order = 2,
                CreditId = "j2",
            },
            new Job
            {
                Id = 3,
                Task = "Director",
                Order = 1,
                CreditId = "j3",
            },
            new Job
            {
                Id = 4,
                Task = "Writer",
                Order = 2,
                CreditId = "j4",
            },
            new Crew
            {
                Id = 1,
                PersonId = 7601,
                MovieId = FullFilmId,
                JobId = 1,
            },
            new Crew
            {
                Id = 2,
                PersonId = 7602,
                MovieId = FullFilmId,
                JobId = 2,
            },
            // One person who writes and directs, as many do.
            new Crew
            {
                Id = 3,
                PersonId = 7603,
                MovieId = OfflineFilmId,
                JobId = 3,
            },
            new Crew
            {
                Id = 4,
                PersonId = 7603,
                MovieId = OfflineFilmId,
                JobId = 4,
            }
        );

    private static void SeedExtras(MediaContext context)
    {
        context.AddRange(
            new Genre { Id = 18, Name = "Drama" },
            new GenreMovie { GenreId = 18, MovieId = FullFilmId },
            new Keyword { Id = 31, Name = "made up" },
            new KeywordMovie { KeywordId = 31, MovieId = FullFilmId },
            new Company
            {
                Id = 41,
                Name = "Placeholder Pictures",
                Homepage = new("https://pictures.example.com/"),
            },
            new CompanyMovie { CompanyId = 41, MovieId = FullFilmId },
            new NoMercy.Database.Models.Media.Media
            {
                Id = Ulid.NewUlid(),
                MovieId = FullFilmId,
                Type = "Trailer",
                Name = "Made-up trailer",
                Site = "YouTube",
                Src = "yt601",
            },
            Picture(91, "poster", "en", "/poster-en.jpg", 5),
            Picture(92, "poster", "fr", "/poster-fr.jpg", 9),
            Picture(93, "backdrop", "en", "/backdrop-en.jpg", 6),
            Picture(94, "backdrop", "de", "/backdrop-de.jpg", 9),
            Picture(95, "backdrop", null, "/backdrop-none.jpg", 4),
            new UserPlaylist
            {
                Id = WeekendId,
                Name = "Weekend",
                UserId = BudgetDatabase.Caller,
            },
            new UserPlaylist
            {
                Id = FridayId,
                Name = "Friday",
                UserId = BudgetDatabase.Caller,
            }
        );
    }

    // The film with a file and the film without one are both on the same services.
    private static void SeedProviders(MediaContext context)
    {
        context.AddRange(
            new WatchProvider
            {
                Id = 61,
                Name = "Made-up Stream",
                DisplayPriority = 1,
            },
            new WatchProvider { Id = 62, Name = "Elsewhere Stream" },
            new WatchProvider
            {
                Id = 63,
                Name = "Second Stream",
                Logo = "/second.png",
                DisplayPriority = 2,
            }
        );

        foreach (int film in (int[])[FullFilmId, OfflineFilmId])
            context.AddRange(
                Offer(film, 61, "US", "flatrate"),
                Offer(film, 61, "US", "rent"),
                Offer(film, 62, "NL", "flatrate"),
                Offer(film, 63, "US", "buy")
            );
    }

    private static WatchProviderMedia Offer(int film, int provider, string country, string type) =>
        new()
        {
            WatchProviderId = provider,
            MovieId = film,
            CountryCode = country,
            ProviderType = type,
            Link = $"https://example.com/watch/{film}",
        };

    private static Image Picture(int id, string type, string? language, string path, double vote) =>
        new()
        {
            Id = id,
            MovieId = FullFilmId,
            Type = type,
            Iso6391 = language,
            FilePath = path,
            VoteAverage = vote,
            _colorPalette = $$$"""{"image":{"darkVibrant":"{{{PictureColor}}}"}}""",
        };
}
