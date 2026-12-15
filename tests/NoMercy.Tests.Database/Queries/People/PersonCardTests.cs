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
using NoMercy.Database.Models.People;
using NoMercy.Database.Queries.People;
using NoMercy.Database.Queries.Titles;
using NoMercy.NmSystem.Domain;
using NoMercy.Tests.Database.Queries.Budget;
using Xunit;

namespace NoMercy.Tests.Database.Queries.People;

/// <summary>A person card reads the same id, name, picture and colors in the people list and in a cast list.</summary>
[Trait("Category", "Unit")]
public sealed class PersonCardTests : IDisposable
{
    private const int FilmId = 5301;
    private const int ActorId = 8301;
    private const int UncreditedId = 8302;
    private const string Palette = """{"profile":{"dominant":"#112233"}}""";

    private static readonly PersonRow Actor = new(
        ActorId,
        "Made Up Actor",
        "/made-up-actor.jpg",
        Palette
    );

    private readonly BudgetDatabase _database = new(movies: 0, shows: 0, extra: Seed);

    public void Dispose() => _database.Dispose();

    private static void Seed(MediaContext context)
    {
        BudgetDatabase.AddMovie(context, FilmId, "Cast Film", BudgetDatabase.FilmsId);
        context.People.AddRange(
            new Person
            {
                Id = ActorId,
                Name = Actor.Name,
                Profile = Actor.Profile,
                Popularity = 5.0,
                _colorPalette = Palette,
            },
            new Person
            {
                Id = UncreditedId,
                Name = "Made Up Stranger",
                Profile = "/made-up-stranger.jpg",
                Popularity = 9.0,
            }
        );
        context.Casts.Add(
            new Cast
            {
                Id = 83010,
                PersonId = ActorId,
                MovieId = FilmId,
            }
        );
    }

    [Fact]
    public async Task Listed_CreditedPerson_ReturnsOnlyTheirCard()
    {
        List<PersonRow> people = await new PeopleQueries(_database).Listed(
            BudgetDatabase.Caller,
            default
        );

        people.Should().Equal(Actor);
    }

    [Fact]
    public async Task Cast_MovieWithOneActor_ReturnsTheSameCardAsThePeopleList()
    {
        List<PersonRow> cast = await new TitleInfoQueries(_database).Cast(
            BudgetDatabase.Caller,
            MediaTypes.MovieMediaType,
            FilmId,
            default
        );

        cast.Should().Equal(Actor);
    }
}
