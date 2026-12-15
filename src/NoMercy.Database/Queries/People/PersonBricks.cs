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
using NoMercy.Database.Models.People;

namespace NoMercy.Database.Queries.People;

/// <summary>The one card of a person, named once, so the people list and every cast or crew row read the same fields.</summary>
internal static class PersonBricks
{
    public static readonly Expression<Func<Person, PersonRow>> Card = person => new PersonRow(
        person.Id,
        person.Name,
        person.Profile,
        person._colorPalette
    );

    public static IQueryable<PersonRow> AsCards(this IQueryable<Person> people) =>
        people.Select(Card);
}
