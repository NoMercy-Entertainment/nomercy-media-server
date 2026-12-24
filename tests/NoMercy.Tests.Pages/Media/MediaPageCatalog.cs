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
using NoMercy.Database.Models.Movies;
using NoMercy.Database.Models.People;
using NoMercy.Database.Models.Playlists;
using NoMercy.Database.Models.TvShows;
using NoMercy.Database.Models.Users;
using NoMercy.Tests.Database.Queries.Budget;

namespace NoMercy.Tests.Pages.Media;

/// <summary>Made-up cast, crew, related titles, seasons, people and lists. Movie 404 sits in a library the caller cannot see.</summary>
internal static class MediaPageCatalog
{
    /// <summary>A living person with facts, links and credits in both kinds of title.</summary>
    public const int PersonId = 7101;

    public static readonly Guid ListId = Guid.Parse("00000000-0000-4000-8000-0000000000a1");
    public static readonly Guid ForeignListId = Guid.Parse("00000000-0000-4000-8000-0000000000a2");

    private static readonly Ulid HiddenLibrary = Ulid.Parse("01JZ0000000000000000000009");

    public static readonly BudgetDatabase Catalog = new(movies: 0, shows: 2, extra: Seed);

    private static void Seed(MediaContext context)
    {
        Ulid films = BudgetDatabase.FilmsId;
        BudgetDatabase.AddMovie(context, 401, "Delta Film", films);
        BudgetDatabase.AddMovie(context, 402, "Bravo Film", films);
        BudgetDatabase.AddMovie(context, 403, "Delta Sequel", films);
        BudgetDatabase.AddMovie(context, 404, "Delta Hidden", HiddenLibrary);

        SeedPeople(context);
        SeedRelated(context);
        SeedSeasons(context);
        SeedLists(context);
    }

    private static void SeedPeople(MediaContext context)
    {
        context.AddRange(
            new Person
            {
                Id = PersonId,
                Name = "Dee Placeholder",
                Biography = "Made up.",
                BirthDay = new DateTime(1980, 5, 17),
                PlaceOfBirth = "Madeupton",
                KnownForDepartment = "Acting",
                Profile = "/dee.jpg",
                ExternalIds = new TmdbPersonExternalIds
                {
                    ImdbId = "nm0000002",
                    InstagramId = "dee_made_up",
                },
            },
            new Person { Id = 7102, Name = "Eli Placeholder" },
            new Person { Id = 7103, Name = "Fay Placeholder" },
            new Role { Id = 1, Order = 2 },
            new Role { Id = 2, Order = 1 },
            new Role { Id = 3, Order = 1 },
            new Role { Id = 4, Order = 1 },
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
            new Cast
            {
                Id = 1,
                PersonId = 7101,
                MovieId = 401,
                RoleId = 1,
            },
            new Cast
            {
                Id = 2,
                PersonId = 7102,
                MovieId = 401,
                RoleId = 2,
            },
            new Cast
            {
                Id = 3,
                PersonId = 7103,
                MovieId = 404,
                RoleId = 4,
            },
            new Cast
            {
                Id = 4,
                PersonId = 7101,
                TvId = 2001,
                RoleId = 3,
            },
            new Crew
            {
                Id = 1,
                PersonId = 7102,
                MovieId = 401,
                JobId = 2,
            },
            new Crew
            {
                Id = 2,
                PersonId = 7101,
                MovieId = 401,
                JobId = 1,
            },
            new Crew
            {
                Id = 3,
                PersonId = 7101,
                MovieId = 404,
                JobId = 3,
            }
        );
    }

    /// <summary>A related show that no library of the server holds.</summary>
    public const int UnheldShow = 9100124;

    private static void SeedRelated(MediaContext context)
    {
        context.AddRange(
            new Recommendation
            {
                Id = 1,
                MediaId = 402,
                MovieFromId = 401,
            },
            new Recommendation
            {
                Id = 2,
                MediaId = 404,
                MovieFromId = 401,
            },
            new Recommendation
            {
                Id = 3,
                MediaId = 2002,
                TvFromId = 2001,
                Title = "Held Related Show",
                Poster = "/held-related.jpg",
            },
            new Recommendation
            {
                Id = 4,
                MediaId = UnheldShow,
                TvFromId = 2001,
                Title = "Related Show Elsewhere",
                Poster = "/related-elsewhere.jpg",
            },
            new Recommendation
            {
                Id = 5,
                MediaId = UnheldShow + 1,
                TvFromId = 2001,
                Title = "Related Show Without A Poster",
            },
            new Similar
            {
                Id = 1,
                MediaId = 403,
                MovieFromId = 401,
            },
            new Similar
            {
                Id = 2,
                MediaId = 404,
                MovieFromId = 401,
            }
        );
    }

    private static void SeedSeasons(MediaContext context)
    {
        context.AddRange(
            new Season
            {
                Id = 1,
                TvId = 2001,
                SeasonNumber = 2,
                EpisodeCount = 4,
            },
            new Season
            {
                Id = 2,
                TvId = 2001,
                SeasonNumber = 1,
                EpisodeCount = 6,
            },
            new Season
            {
                Id = 3,
                TvId = 2002,
                SeasonNumber = 1,
                EpisodeCount = 1,
            }
        );
    }

    private static void SeedLists(MediaContext context)
    {
        Guid caller = BudgetDatabase.Caller;
        context.AddRange(
            new UserPlaylist
            {
                Id = ListId,
                Name = "Weekend",
                Description = "Films for a rainy day",
                UserId = caller,
            },
            new UserPlaylist
            {
                Id = ForeignListId,
                Name = "Not mine",
                UserId = Guid.NewGuid(),
            },
            Item(ListId, 1, PlaylistItemKind.Movie, movie: 403),
            Item(ListId, 2, PlaylistItemKind.Tv, tv: 2001),
            Item(ListId, 3, PlaylistItemKind.Movie, movie: 404),
            Item(ListId, 4, PlaylistItemKind.Movie, movie: 401),
            Item(ForeignListId, 1, PlaylistItemKind.Movie, movie: 402),
            new WatchListItem { UserId = caller, MovieId = 401 }
        );
    }

    private static PlaylistItem Item(
        Guid list,
        int order,
        PlaylistItemKind kind,
        int? movie = null,
        int? tv = null
    ) =>
        new()
        {
            UserPlaylistId = list,
            Order = order,
            Kind = kind,
            MovieId = movie,
            TvId = tv,
        };
}
