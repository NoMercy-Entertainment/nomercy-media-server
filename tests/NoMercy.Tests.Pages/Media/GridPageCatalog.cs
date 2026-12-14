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
using NoMercy.Database.Models.Movies;
using NoMercy.Database.Models.People;
using NoMercy.Database.Models.TvShows;
using NoMercy.Tests.Database.Queries.Budget;

namespace NoMercy.Tests.Pages.Media;

/// <summary>Made-up genres, anime groups, people, a collection and a special. Read only, so shared.</summary>
internal static class GridPageCatalog
{
    public static readonly Ulid SpecialId = Ulid.Parse("01JZ00000000000000000000B1");

    public static readonly Ulid EmptySpecialId = Ulid.Parse("01JZ00000000000000000000B2");

    private static readonly Ulid HiddenLibrary = Ulid.Parse("01JZ0000000000000000000009");

    /// <summary>Movies 301 to 303 and the shows 2001 and 2002 are seen; movie 304 sits in a library the caller cannot see.</summary>
    public static readonly BudgetDatabase Catalog = new(movies: 0, shows: 2, extra: Seed);

    private static void Seed(MediaContext context)
    {
        Ulid films = BudgetDatabase.FilmsId;
        BudgetDatabase.AddMovie(context, 301, "Alpha Film", films).ReleaseDate = new(2020, 1, 1);
        BudgetDatabase.AddMovie(context, 302, "Charlie Film", films).ReleaseDate = new(2019, 1, 1);
        BudgetDatabase.AddMovie(context, 303, "Echo Film", films);
        BudgetDatabase.AddMovie(context, 304, "Hidden Film", HiddenLibrary).ReleaseDate = new(
            2018,
            1,
            1
        );

        SeedGenres(context);
        SeedAnime(context);
        SeedPeople(context);
        SeedCollectionAndSpecial(context);
    }

    private static void SeedGenres(MediaContext context)
    {
        context.AddRange(
            new Genre { Id = 28, Name = "Action" },
            new Genre { Id = 12, Name = "Comedy" },
            new Genre { Id = 99, Name = "Hidden" },
            new GenreMovie { GenreId = 28, MovieId = 301 },
            new GenreMovie { GenreId = 28, MovieId = 304 },
            new GenreTv { GenreId = 28, TvId = 2001 },
            new GenreMovie { GenreId = 12, MovieId = 302 },
            new GenreTv { GenreId = 12, TvId = 2002 },
            new GenreMovie { GenreId = 99, MovieId = 304 }
        );
    }

    private static void SeedAnime(MediaContext context)
    {
        context.AddRange(
            new AnimeTheme { Id = 1, Name = "Mecha" },
            new AnimeTheme { Id = 2, Name = "Isekai" },
            new AnimeTheme { Id = 3, Name = "Ghost" },
            new AnimeThemeMovie { AnimeThemeId = 1, MovieId = 301 },
            new AnimeThemeTv { AnimeThemeId = 1, TvId = 2001 },
            new AnimeThemeMovie { AnimeThemeId = 2, MovieId = 302 },
            new AnimeThemeMovie { AnimeThemeId = 3, MovieId = 304 },
            new AnimeDemographic { Id = 1, Name = "Shounen" },
            new AnimeDemographic { Id = 2, Name = "Seinen" },
            new AnimeDemographicMovie { AnimeDemographicId = 1, MovieId = 301 },
            new AnimeDemographicTv { AnimeDemographicId = 2, TvId = 2002 },
            new AnimeSeason
            {
                Id = 1,
                Year = 2021,
                Quarter = "WINTER",
            },
            new AnimeSeason
            {
                Id = 2,
                Year = 2022,
                Quarter = "FALL",
            },
            new AnimeSeason
            {
                Id = 3,
                Year = 2022,
                Quarter = "SPRING",
            },
            new AnimeSeasonMovie { AnimeSeasonId = 1, MovieId = 301 },
            new AnimeSeasonMovie { AnimeSeasonId = 2, MovieId = 302 },
            new AnimeSeasonTv { AnimeSeasonId = 3, TvId = 2001 }
        );
    }

    private static void SeedPeople(MediaContext context)
    {
        context.AddRange(
            new Person
            {
                Id = 7001,
                Name = "Ann Placeholder",
                Popularity = 5,
            },
            new Person
            {
                Id = 7002,
                Name = "Bob Placeholder",
                Popularity = 9,
            },
            new Person
            {
                Id = 7003,
                Name = "Cy Placeholder",
                Popularity = 99,
            },
            new Cast
            {
                Id = 1,
                PersonId = 7001,
                TvId = 2001,
            },
            new Cast
            {
                Id = 2,
                PersonId = 7002,
                MovieId = 301,
            },
            new Cast
            {
                Id = 3,
                PersonId = 7003,
                MovieId = 304,
            }
        );
    }

    private static void SeedCollectionAndSpecial(MediaContext context)
    {
        context.AddRange(
            new Collection
            {
                Id = 601,
                Title = "Bravo Collection",
                TitleSort = "bravo collection",
                LibraryId = BudgetDatabase.FilmsId,
                Library = null!,
            },
            new CollectionMovie(601, 301),
            new CollectionMovie(601, 302),
            new Special
            {
                Id = SpecialId,
                Title = "Made Up Special",
                TitleSort = "made up special",
                Order = 1,
            },
            new Special
            {
                Id = EmptySpecialId,
                Title = "Made Up Empty Special",
                TitleSort = "made up empty special",
                Order = 2,
            },
            new SpecialItem
            {
                SpecialId = SpecialId,
                MovieId = 302,
                Order = 1,
            },
            new SpecialItem
            {
                SpecialId = SpecialId,
                EpisodeId = 20010,
                Order = 2,
            },
            new SpecialItem
            {
                SpecialId = SpecialId,
                MovieId = 301,
                Order = 3,
            }
        );
    }
}
