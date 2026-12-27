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

using System.Linq.Expressions;
using Microsoft.EntityFrameworkCore;
using NoMercy.Database.Models.People;

namespace NoMercy.Database.Queries.People;

/// <summary>The one card of a person, named once, so the people list and every cast or crew row read the same fields.</summary>
internal static class PersonBricks
{
    /// <summary>A person with the words of their credit: a character, a job, or none.</summary>
    internal sealed class PersonCredit
    {
        public required Person Person { get; init; }
        public string? Text { get; init; }
        public int? Order { get; init; }
    }

    private static readonly Expression<Func<PersonCredit, PersonRow>> Card =
        credit => new PersonRow(
            credit.Person.Id,
            credit.Person.Name,
            credit.Person.Profile,
            credit.Person._colorPalette,
            credit.Person.DeathDay != null,
            credit.Text,
            credit.Order
        );

    public static IQueryable<PersonRow> AsCards(this IQueryable<Person> people) =>
        people.Select(person => new PersonCredit { Person = person, Text = null }).Select(Card);

    private static readonly Expression<Func<Cast, PersonCredit>> AsRole = cast => new PersonCredit
    {
        Person = cast.Person,
        Text = cast.Role.Character,
        Order = cast.Role.Order,
    };

    private static readonly Expression<Func<Crew, PersonCredit>> AsJob = crew => new PersonCredit
    {
        Person = crew.Person,
        Text = crew.Job.Task,
        Order = crew.Job.Order,
    };

    // Two credits with the same place: today's pages take the earlier film, and an episode before its show.

    /// <summary>The credits by the order of the role: the leads first. A role without an order comes last.</summary>
    public static IQueryable<PersonCredit> ByRole(this IQueryable<Cast> casts) =>
        casts
            .OrderBy(cast => cast.Role.Order == null)
            .ThenBy(cast => cast.Role.Order)
            .ThenBy(cast => cast.MovieId)
            .ThenBy(cast => cast.EpisodeId == null)
            .ThenBy(cast => cast.EpisodeId)
            .ThenBy(cast => cast.Id)
            .Select(AsRole);

    /// <summary>The credits by the order of the job; a job without an order comes last.</summary>
    public static IQueryable<PersonCredit> ByJob(this IQueryable<Crew> crews) =>
        crews
            .OrderBy(crew => crew.Job.Order == null)
            .ThenBy(crew => crew.Job.Order)
            .ThenBy(crew => crew.MovieId)
            .ThenBy(crew => crew.EpisodeId == null)
            .ThenBy(crew => crew.EpisodeId)
            .ThenBy(crew => crew.Id)
            .Select(AsJob);

    /// <summary>The first <paramref name="count"/> people of each title, each once: of the movies, then of the shows.</summary>
    public static async Task<List<PersonRow>> FirstOfEachTitle(
        this IQueryable<Cast> casts,
        int count,
        CancellationToken ct
    )
    {
        List<int> first = await casts
            .Select(cast => new Seat
            {
                Id = cast.Id,
                MovieId = cast.MovieId,
                TvId = cast.TvId,
                Order = cast.Role.Order,
            })
            .FirstSeats(count, ct);

        return await casts
            .Where(cast => first.Contains(cast.Id))
            .OrderBy(cast => cast.MovieId == null)
            .ThenBy(cast => cast.MovieId)
            .ThenBy(cast => cast.TvId)
            .ThenBy(cast => cast.Role.Order)
            .ThenBy(cast => cast.Id)
            .Select(AsRole)
            .EachOnce(PersonRows.NoLimit, ct);
    }

    /// <summary>The first <paramref name="count"/> makers of each title, each once: of the movies, then of the shows.</summary>
    public static async Task<List<PersonRow>> FirstOfEachTitle(
        this IQueryable<Crew> crews,
        int count,
        CancellationToken ct
    )
    {
        List<int> first = await crews
            .Select(crew => new Seat
            {
                Id = crew.Id,
                MovieId = crew.MovieId,
                TvId = crew.TvId,
                Order = crew.Job.Order,
            })
            .FirstSeats(count, ct);

        return await crews
            .Where(crew => first.Contains(crew.Id))
            .OrderBy(crew => crew.MovieId == null)
            .ThenBy(crew => crew.MovieId)
            .ThenBy(crew => crew.TvId)
            .ThenBy(crew => crew.Job.Order)
            .ThenBy(crew => crew.Id)
            .Select(AsJob)
            .EachOnce(PersonRows.NoLimit, ct);
    }

    /// <summary>One credit of a title, as much of it as its place in the title needs.</summary>
    private sealed class Seat
    {
        public int Id { get; init; }
        public int? MovieId { get; init; }
        public int? TvId { get; init; }
        public int? Order { get; init; }
    }

    // SQLite has no form for "the first of each group" here, so the places are read and cut in memory.
    private static async Task<List<int>> FirstSeats(
        this IQueryable<Seat> seats,
        int count,
        CancellationToken ct
    ) =>
        [
            .. (await seats.ToListAsync(ct))
                .GroupBy(seat => (seat.MovieId, seat.TvId))
                .SelectMany(title =>
                    title.OrderBy(seat => seat.Order).ThenBy(seat => seat.Id).Take(count)
                )
                .Select(seat => seat.Id),
        ];

    /// <summary>The credits as a row of people, each once.</summary>
    public static async Task<List<PersonRow>> EachOnce(
        this IQueryable<PersonCredit> credits,
        int limit,
        CancellationToken ct
    ) => (await credits.Select(Card).AsNoTracking().ToListAsync(ct)).EachOnce(limit);
}
