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
    }

    private static readonly Expression<Func<PersonCredit, PersonRow>> Card =
        credit => new PersonRow(
            credit.Person.Id,
            credit.Person.Name,
            credit.Person.Profile,
            credit.Person._colorPalette,
            credit.Person.DeathDay != null,
            credit.Text
        );

    public static IQueryable<PersonRow> AsCards(this IQueryable<Person> people) =>
        people.Select(person => new PersonCredit { Person = person, Text = null }).Select(Card);

    /// <summary>The credits by the order of the role, then by name; a role without an order comes last.</summary>
    public static IQueryable<PersonCredit> ByRole(this IQueryable<Cast> casts) =>
        casts
            .OrderBy(cast => cast.Role.Order == null)
            .ThenBy(cast => cast.Role.Order)
            .ThenBy(cast => cast.Person.Name)
            .ThenBy(cast => cast.Id)
            .Select(cast => new PersonCredit { Person = cast.Person, Text = cast.Role.Character });

    /// <summary>The credits by the order of the job, then by name; a job without an order comes last.</summary>
    public static IQueryable<PersonCredit> ByJob(this IQueryable<Crew> crews) =>
        crews
            .OrderBy(crew => crew.Job.Order == null)
            .ThenBy(crew => crew.Job.Order)
            .ThenBy(crew => crew.Person.Name)
            .ThenBy(crew => crew.Id)
            .Select(crew => new PersonCredit { Person = crew.Person, Text = crew.Job.Task });

    /// <summary>Each person once, with their first credit: first the people with a picture, then the others.</summary>
    public static async Task<List<PersonRow>> EachOnce(
        this IQueryable<PersonCredit> credits,
        int limit,
        CancellationToken ct
    )
    {
        List<PersonRow> rows = await credits.Select(Card).AsNoTracking().ToListAsync(ct);

        return
        [
            .. rows.DistinctBy(row => row.Id)
                .OrderBy(row => string.IsNullOrEmpty(row.Profile))
                .Take(limit),
        ];
    }
}
