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

    /// <summary>Each person once, with their first credit: first the people with a picture, then the others.</summary>
    public static List<PersonRow> EachOnce(this IEnumerable<PersonRow> people, int limit) =>
        [
            .. people
                .DistinctBy(person => person.Id)
                .OrderBy(person => string.IsNullOrEmpty(person.Profile))
                .Take(limit),
        ];
}
