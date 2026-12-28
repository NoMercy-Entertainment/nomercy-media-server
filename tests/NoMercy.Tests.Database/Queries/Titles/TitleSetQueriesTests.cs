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
using NoMercy.Database.Queries.People;
using NoMercy.Database.Queries.Titles;
using NoMercy.Tests.Database.Queries.Budget;
using Xunit;

namespace NoMercy.Tests.Database.Queries.Titles;

/// <summary>What the page of a collection or a special reads: totals, marks and pictures of its titles.</summary>
[Trait("Category", "Unit")]
public class TitleSetQueriesTests
{
    private const int CollectionId = 611;
    private const int Early = 311;
    private const int Late = 312;

    // The first show of the budget database, with its first episode.
    private const int EpisodeId = 20010;
    private const int ShowId = 2001;

    private const int PeoplePerTitle = 15;

    private static readonly Ulid SpecialId = Ulid.Parse("01JZ00000000000000000000C1");

    private static readonly BudgetDatabase Database = new(movies: 0, shows: 1, extra: Seed);

    private static CollectionInfoQueries Collections(Guid? user = null) =>
        new(Database.Viewing(user));

    private static SpecialInfoQueries Specials(Guid? user = null) => new(Database.Viewing(user));

    private static void Seed(MediaContext context)
    {
        Movie early = BudgetDatabase.AddMovie(context, Early, "Early", BudgetDatabase.FilmsId);
        early.ReleaseDate = new(2001, 5, 1);
        early.Runtime = 90;
        Movie late = BudgetDatabase.AddMovie(context, Late, "Late", BudgetDatabase.FilmsId);
        late.ReleaseDate = new(2011, 5, 1);
        late.Runtime = 30;

        context.AddRange(
            new Genre { Id = 28, Name = "Action" },
            new GenreMovie { GenreId = 28, MovieId = Early },
            new GenreMovie { GenreId = 28, MovieId = Late },
            new Keyword { Id = 31, Name = "robot" },
            new KeywordMovie { KeywordId = 31, MovieId = Late }
        );
        SeedCollection(context);
        SeedSpecial(context);
        SeedPosters(context);
        SeedPeople(context);
    }

    // The late film has 16 people and is stored first; its lead has another part in the early film and in the show.
    private static void SeedPeople(MediaContext context)
    {
        for (int id = 1; id <= PeoplePerTitle + 1; id++)
            context.People.Add(new() { Id = id, Name = $"Person {id:D2}" });

        for (int id = 1; id <= PeoplePerTitle + 1; id++)
            AddRole(context, id, person: id, order: id, movie: Late);

        AddRole(context, 101, person: PeoplePerTitle, order: 1, movie: Early);
        AddRole(context, 102, person: 1, order: 0, show: ShowId);
    }

    private static void AddRole(
        MediaContext context,
        int id,
        int person,
        int order,
        int? movie = null,
        int? show = null
    ) =>
        context.AddRange(
            new Role
            {
                Id = id,
                Character = $"Part {id}",
                Order = order,
                CreditId = $"r{id}",
            },
            new Cast
            {
                Id = id,
                PersonId = person,
                MovieId = movie,
                TvId = show,
                RoleId = id,
                CreditId = $"r{id}",
            }
        );

    [Fact]
    public async Task SpecialCast_IsTheFirstFifteenOfEachTitle_WithTheirPartInTheFirstTitle()
    {
        List<PersonRow> cast = await Specials().Cast($"{SpecialId}", default);

        Assert.Equal(
            Enumerable.Range(1, PeoplePerTitle).Select(id => (id, $"Part {id}")),
            cast.Select(person => (person.Id, person.Credit!))
        );
    }

    [Fact]
    public async Task CollectionCast_WithTheSamePlaceInTwoFilms_NamesTheOneOfTheEarlierFilmFirst()
    {
        List<PersonRow> cast = await Collections().Cast($"{CollectionId}", default);

        Assert.Equal([PeoplePerTitle, 1, 2], cast.Take(3).Select(person => person.Id));
        Assert.Equal(PeoplePerTitle + 1, cast.Count);
    }

    private static void SeedCollection(MediaContext context) =>
        context.AddRange(
            new Collection
            {
                Id = CollectionId,
                Title = "Saga",
                TitleSort = "saga",
                LibraryId = BudgetDatabase.FilmsId,
                Library = null!,
            },
            new CollectionMovie(CollectionId, Early),
            new CollectionMovie(CollectionId, Late),
            new CollectionUser { CollectionId = CollectionId, UserId = BudgetDatabase.Caller },
            new WatchListItem { UserId = BudgetDatabase.Caller, CollectionId = CollectionId }
        );

    private static void SeedSpecial(MediaContext context) =>
        context.AddRange(
            new Special
            {
                Id = SpecialId,
                Title = "Picked",
                TitleSort = "picked",
                Order = 1,
            },
            new SpecialItem
            {
                SpecialId = SpecialId,
                MovieId = Late,
                Order = 1,
            },
            new SpecialItem
            {
                SpecialId = SpecialId,
                EpisodeId = EpisodeId,
                Order = 2,
            },
            new WatchListItem { UserId = BudgetDatabase.Caller, SpecialId = SpecialId }
        );

    private static void SeedPosters(MediaContext context) =>
        context.AddRange(
            Enumerable
                .Range(1, 3)
                .Select(vote => new Image
                {
                    FilePath = $"/late-{vote}.jpg",
                    Type = "poster",
                    Iso6391 = "en",
                    VoteAverage = vote,
                    MovieId = Late,
                })
        );

    [Fact]
    public async Task CollectionHead_AddsUpItsMovies()
    {
        TitleSetHead? head = await Collections().Head($"{CollectionId}", default);

        Assert.Equal(
            (2001, 2011, 120 * 60),
            (head?.Facts.FirstYear, head?.Facts.LastYear, head?.Facts.DurationSeconds)
        );
        Assert.Equal(["Action"], head?.Facts.Genres.Select(genre => genre.Name));
    }

    /// <summary>Today's answer of a special carries no keywords; one with many titles would list hundreds.</summary>
    [Fact]
    public async Task Head_OfACollectionListsTheKeywords_OfASpecialNone()
    {
        TitleSetHead? collection = await Collections().Head($"{CollectionId}", default);
        TitleSetHead? special = await Specials().Head($"{SpecialId}", default);

        Assert.Equal(["robot"], collection?.Facts.Keywords.Select(keyword => keyword.Name));
        Assert.Empty(special!.Facts.Keywords);
    }

    [Fact]
    public async Task CollectionHead_OnTheWatchListOfTheViewer_SaysSo()
    {
        TitleSetHead? head = await Collections().Head($"{CollectionId}", default);

        Assert.Equal((true, true), (head?.Liked, head?.OnWatchList));
    }

    [Fact]
    public async Task SpecialHead_OnTheWatchListOfTheViewer_SaysSo()
    {
        TitleSetHead? head = await Specials().Head($"{SpecialId}", default);

        Assert.Equal((false, true), (head?.Liked, head?.OnWatchList));
    }

    [Theory]
    [InlineData("999")]
    [InlineData("not-a-number")]
    public async Task CollectionHead_OfAnUnknownId_IsNothing(string id)
    {
        Assert.Null(await Collections().Head(id, default));
        Assert.Empty(await Collections().Cast(id, default));
    }

    [Fact]
    public async Task Collection_OfAViewerWithoutTheLibrary_IsNothing()
    {
        CollectionInfoQueries queries = Collections(Guid.NewGuid());

        Assert.Null(await queries.Head($"{CollectionId}", default));
        Assert.Empty(await queries.Images($"{CollectionId}", "poster", default));
    }

    [Fact]
    public async Task Images_ACollectionGivesAll_ASpecialTheTwoBestOfEachTitle()
    {
        List<TitlePicture> all = await Collections().Images($"{CollectionId}", "poster", default);
        List<TitlePicture> best = await Specials().Images($"{SpecialId}", "poster", default);

        Assert.Equal(
            ["/late-3.jpg", "/late-2.jpg", "/late-1.jpg", $"/x-{Early}.jpg", $"/x-{Late}.jpg"],
            all.Select(picture => picture.FilePath)
        );
        Assert.Equal(["/late-3.jpg", "/late-2.jpg"], best.Select(picture => picture.FilePath));
    }
}
