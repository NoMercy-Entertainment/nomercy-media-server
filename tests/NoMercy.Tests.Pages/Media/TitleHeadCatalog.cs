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
using NoMercy.Database.Models.Media;
using NoMercy.Database.Models.Movies;
using NoMercy.Database.Models.People;
using NoMercy.Database.Models.TvShows;
using NoMercy.Database.Models.Users;
using NoMercy.Tests.Database.Queries.Budget;

namespace NoMercy.Tests.Pages.Media;

/// <summary>A made-up film, show and person with every fact a head shows. Read only, so shared.</summary>
internal static class TitleHeadCatalog
{
    public const int FilmId = 501;
    public const int ShowId = 2001;
    public const int PersonId = 7201;

    public static readonly BudgetDatabase Catalog = new(movies: 0, shows: 1, extra: Seed);

    private static void Seed(MediaContext context)
    {
        SeedFilm(context);
        SeedShow(context);
        context.Add(
            new Person
            {
                Id = PersonId,
                Name = "Gil Placeholder",
                Biography = "Made up life.",
                BirthDay = new DateTime(1970, 3, 9),
                DeathDay = new DateTime(2020, 11, 2),
                PlaceOfBirth = "Madeupville",
                KnownForDepartment = "Directing",
                Profile = "/gil.jpg",
                ExternalIds = new TmdbPersonExternalIds
                {
                    ImdbId = "nm0000001",
                    InstagramId = "gil_made_up",
                },
            }
        );
    }

    private static void SeedFilm(MediaContext context)
    {
        Movie film = BudgetDatabase.AddMovie(context, FilmId, "Head Film", BudgetDatabase.FilmsId);
        film.ReleaseDate = new DateTime(2019, 5, 17);
        film.VoteAverage = 7.5;
        film.ImdbId = "tt0000501";
        VideoFile file = context.VideoFiles.Local.First(row => row.MovieId == FilmId);
        file.Duration = "01:30:00";

        context.AddRange(
            new Genre { Id = 18, Name = "Drama" },
            new GenreMovie { GenreId = 18, MovieId = FilmId },
            new Keyword { Id = 31, Name = "made up" },
            new KeywordMovie { KeywordId = 31, MovieId = FilmId },
            new Company
            {
                Id = 41,
                Name = "Placeholder Pictures",
                Logo = "/pp.png",
            },
            new CompanyMovie { CompanyId = 41, MovieId = FilmId },
            new Certification
            {
                Id = 51,
                Iso31661 = "US",
                Rating = "PG-13",
                Order = 1,
            },
            new CertificationMovie { CertificationId = 51, MovieId = FilmId },
            new NoMercy.Database.Models.Media.Media
            {
                Id = Ulid.NewUlid(),
                MovieId = FilmId,
                Type = "Trailer",
                Name = "Made-up trailer",
                Site = "YouTube",
                Src = "abc123",
            },
            new Image
            {
                Id = 90501,
                MovieId = FilmId,
                Type = "backdrop",
                FilePath = "/head-backdrop.jpg",
                VoteAverage = 5,
            },
            new WatchProvider
            {
                Id = 61,
                Name = "Made-up Stream",
                Logo = "/ms.png",
            },
            new WatchProviderMedia
            {
                WatchProviderId = 61,
                MovieId = FilmId,
                CountryCode = "US",
                ProviderType = "flatrate",
                Link = "https://example.com/watch",
            },
            new MovieUser(FilmId, BudgetDatabase.Caller),
            new WatchListItem { UserId = BudgetDatabase.Caller, MovieId = FilmId },
            new UserData
            {
                UserId = BudgetDatabase.Caller,
                MovieId = FilmId,
                VideoFileId = file.Id,
                Time = 600,
                Type = "movie",
            }
        );
    }

    private static void SeedShow(MediaContext context)
    {
        Tv show = context.Tvs.Local.First(row => row.Id == ShowId);
        show.FirstAirDate = new DateTime(2018, 9, 1);
        show.VoteAverage = 8.25;
        show.ImdbId = "tt0002001";
        show.TvdbId = 2001001;
        Episode first = context.Episodes.Local.First(row => row.Id == ShowId * 10);
        Episode second = context.Episodes.Local.First(row => row.Id == (ShowId * 10) + 1);
        first.SeasonId = 7001;
        second.SeasonId = 7001;
        first.Overview = "First made-up episode.";
        first.Still = "/still-1.jpg";
        first.AirDate = new DateTime(2018, 9, 1);
        VideoFile file = context.VideoFiles.Local.First(row => row.EpisodeId == first.Id);
        file.Duration = "00:40:00";

        context.AddRange(
            new Season
            {
                Id = 7001,
                TvId = ShowId,
                SeasonNumber = 1,
                EpisodeCount = 2,
            },
            new Network
            {
                Id = 71,
                Name = "Made-up Network",
                Logo = "/mn.png",
            },
            new NetworkTv { NetworkId = 71, TvId = ShowId },
            new UserData
            {
                UserId = BudgetDatabase.Caller,
                TvId = ShowId,
                VideoFileId = file.Id,
                Time = 1200,
                Type = "tv",
            }
        );
    }
}
