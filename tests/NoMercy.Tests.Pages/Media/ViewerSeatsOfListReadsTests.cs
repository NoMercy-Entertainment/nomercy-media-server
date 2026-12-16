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
using NoMercy.Database;
using NoMercy.Database.Models.Common;
using NoMercy.Database.Models.Libraries;
using NoMercy.Database.Models.Movies;
using NoMercy.Database.Models.People;
using NoMercy.Database.Models.Users;
using NoMercy.Database.Queries.People;
using NoMercy.Database.Queries.Progress;
using NoMercy.Database.Queries.Titles;
using NoMercy.Database.Viewers;
using NoMercy.Tests.Database.Queries.Budget;
using Xunit;

namespace NoMercy.Tests.Pages.Media;

/// <summary>
/// The list, people, search, collection and progress reads open the viewer's context: a viewer
/// without a seat sees nothing, even when the id passed in belongs to a user who has one.
/// </summary>
[Trait("Category", "MediaPages")]
public sealed class ViewerSeatsOfListReadsTests : IDisposable
{
    private const int FilmId = 7001;
    private const int PersonId = 7101;
    private const int CollectionId = 7201;
    private const int GenreId = 28;
    private const int ShowId = 2001;

    private static readonly Guid Stranger = Guid.Parse("00000000-0000-4000-8000-000000000042");

    private readonly BudgetDatabase _database = new(movies: 0, shows: 1, extra: Seed);

    public void Dispose() => _database.Dispose();

    private static void Seed(MediaContext context)
    {
        BudgetDatabase.AddMovie(context, FilmId, "Seat Film", BudgetDatabase.FilmsId);
        context.People.Add(new Person { Id = PersonId, Name = "Made Up Person" });
        context.Casts.Add(
            new Cast
            {
                Id = 71010,
                PersonId = PersonId,
                MovieId = FilmId,
            }
        );
        context.Crews.Add(
            new Crew
            {
                Id = 71011,
                PersonId = PersonId,
                MovieId = FilmId,
            }
        );
        context.WatchListItems.Add(
            new WatchListItem { UserId = BudgetDatabase.Caller, MovieId = FilmId }
        );
        context.Genres.Add(new Genre { Id = GenreId, Name = "Action" });
        context.GenreMovie.Add(new GenreMovie { GenreId = GenreId, MovieId = FilmId });
        context.Collections.Add(
            new Collection
            {
                Id = CollectionId,
                Title = "Seat Collection",
                TitleSort = "seat collection",
                LibraryId = BudgetDatabase.FilmsId,
                Library = null!,
            }
        );
        context.CollectionMovie.Add(new CollectionMovie(CollectionId, FilmId));
    }

    private ViewerContexts Member => _database.Viewing();

    private ViewerContexts Outsider => _database.Viewing(Stranger);

    private static readonly Guid Caller = BudgetDatabase.Caller;

    [Fact]
    public async Task People_ViewerWithoutTheLibrary_ListsNobody() =>
        (await new PeopleQueries(Outsider).Listed(Caller, default)).Should().BeEmpty();

    [Fact]
    public async Task People_ViewerWithTheLibrary_ListsThePerson() =>
        (await new PeopleQueries(Member).Listed(Caller, default))
            .Select(person => person.Id)
            .Should()
            .Equal(PersonId);

    [Fact]
    public async Task WatchList_ViewerWithoutTheLibrary_ListsNothing() =>
        (await new WatchListQueries(Outsider).Titles(Caller, "en", default)).Should().BeEmpty();

    [Fact]
    public async Task WatchList_ViewerWithTheLibrary_ListsTheTitle() =>
        (await new WatchListQueries(Member).Titles(Caller, "en", default))
            .Select(card => card.Id)
            .Should()
            .Equal(FilmId);

    [Fact]
    public async Task PersonCredits_ViewerWithoutTheLibrary_ActsAndMakesNothing()
    {
        PersonDetailQueries queries = new(Outsider);

        (await queries.Acting(Caller, PersonId, "en", default)).Should().BeEmpty();
        (await queries.Making(Caller, PersonId, "en", default)).Should().BeEmpty();
    }

    [Fact]
    public async Task PersonCredits_ViewerWithTheLibrary_ListsTheTitle()
    {
        PersonDetailQueries queries = new(Member);

        (await queries.Acting(Caller, PersonId, "en", default))
            .Select(card => card.Id)
            .Should()
            .Equal(FilmId);
        (await queries.Making(Caller, PersonId, "en", default))
            .Select(card => card.Id)
            .Should()
            .Equal(FilmId);
    }

    [Fact]
    public async Task Genre_ViewerWithoutTheLibrary_ListsNothing() =>
        (await new TitleListQueries(Outsider).OfGenre(Caller, GenreId, "en", default))
            .Should()
            .BeEmpty();

    [Fact]
    public async Task Genre_ViewerWithTheLibrary_ListsTheTitle() =>
        (await new TitleListQueries(Member).OfGenre(Caller, GenreId, "en", default))
            .Select(card => card.Id)
            .Should()
            .Equal(FilmId);

    [Fact]
    public async Task CollectionTitles_ViewerWithoutTheLibrary_ListsNothing() =>
        (await new TitleListQueries(Outsider).OfCollection(Caller, CollectionId, "en", default))
            .Should()
            .BeEmpty();

    [Fact]
    public async Task CollectionTitles_ViewerWithTheLibrary_ListsTheMovie() =>
        (await new TitleListQueries(Member).OfCollection(Caller, CollectionId, "en", default))
            .Select(card => card.Id)
            .Should()
            .Equal(FilmId);

    [Fact]
    public async Task Search_ViewerWithoutTheLibrary_FindsNothing() =>
        (await new TitleSearchQueries(Outsider).Titles(Caller, "seat", "en", default))
            .Should()
            .BeEmpty();

    [Fact]
    public async Task Search_ViewerWithTheLibrary_FindsTheTitle() =>
        (await new TitleSearchQueries(Member).Titles(Caller, "seat", "en", default))
            .Select(card => card.Id)
            .Should()
            .Equal(FilmId);

    [Fact]
    public async Task CollectionPage_ViewerWithoutTheLibrary_HasNoCardAndNoPeople()
    {
        CollectionInfoQueries queries = new(Outsider);

        (await queries.Card(Caller, CollectionId, "en", default)).Should().BeNull();
        (await queries.Cast(Caller, CollectionId, default)).Should().BeEmpty();
        (await queries.Crew(Caller, CollectionId, default)).Should().BeEmpty();
    }

    [Fact]
    public async Task CollectionPage_ViewerWithTheLibrary_HasTheCardAndThePerson()
    {
        CollectionInfoQueries queries = new(Member);

        (await queries.Card(Caller, CollectionId, "en", default))!
            .Id.Should()
            .Be(CollectionId.ToString());
        (await queries.Cast(Caller, CollectionId, default))
            .Select(person => person.Id)
            .Should()
            .Equal(PersonId);
    }

    [Fact]
    public async Task ShowResume_ViewerWithoutTheLibrary_HasNoPlace() =>
        (await new ProgressQueries(Outsider).ShowResume(Caller, ShowId, 90, default))
            .Should()
            .BeNull();

    [Fact]
    public async Task ShowResume_ViewerWithTheLibrary_HasAPlace() =>
        (await new ProgressQueries(Member).ShowResume(Caller, ShowId, 90, default))
            .Should()
            .NotBeNull();
}
