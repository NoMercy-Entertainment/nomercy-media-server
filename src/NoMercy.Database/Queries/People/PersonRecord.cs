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

using NoMercy.Database.Models.People;

namespace NoMercy.Database.Queries.People;

/// <summary>All a person page tells about one person, from the server's own data or from TMDB.</summary>
/// <param name="Pictures">The paths of their portraits, the best one first</param>
/// <param name="Credits">What they did, the newest title first</param>
public sealed record PersonRecord(
    PersonFacts Facts,
    bool IsAdult,
    TmdbGender Gender,
    IReadOnlyList<string> Pictures,
    IReadOnlyList<PersonCredit> Credits
);
