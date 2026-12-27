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

namespace NoMercy.Database.Queries.People;

/// <summary>How a row of people is cut, wherever the people come from.</summary>
public static class PersonRows
{
    /// <summary>How many people a cast row holds, as today's info page.</summary>
    public const int CastLimit = 150;

    /// <summary>How many people a crew row holds, as today's info page.</summary>
    public const int CrewLimit = 50;

    /// <summary>For a read that keeps every person: the page sorts them before it cuts.</summary>
    public const int NoLimit = int.MaxValue;

    /// <summary>One card per name, the people with a picture first, sorted and then cut.</summary>
    public static List<PersonRow> Arranged(
        this IEnumerable<PersonRow> people,
        PeopleOrder order,
        int limit
    )
    {
        IOrderedEnumerable<PersonRow> pictured = people
            .DistinctBy(person => person.Name, StringComparer.Ordinal)
            .OrderBy(person => string.IsNullOrEmpty(person.Profile));
        IOrderedEnumerable<PersonRow> sorted = order switch
        {
            PeopleOrder.Role => pictured.ThenBy(person => person.Order ?? 0),
            PeopleOrder.Picture => pictured.ThenBy(
                person => person.Profile,
                StringComparer.Ordinal
            ),
            PeopleOrder.Name => pictured.ThenBy(person => person.Name, StringComparer.Ordinal),
            PeopleOrder.RoleThenName => pictured
                .ThenBy(person => person.Order ?? int.MaxValue)
                .ThenBy(person => person.Name.ToLowerInvariant(), StringComparer.Ordinal),
            _ => throw new ArgumentOutOfRangeException(nameof(order)),
        };

        return [.. sorted.Take(limit)];
    }

    /// <summary>Each person once, with their first credit: first the people with a picture, then the others.</summary>
    public static List<PersonRow> EachOnce(this IEnumerable<PersonRow> people, int limit) =>
        [
            .. people
                .DistinctBy(person => person.Id)
                .OrderBy(person => string.IsNullOrEmpty(person.Profile))
                .Take(limit),
        ];
}
