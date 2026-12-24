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

namespace NoMercy.Database.Queries.Titles;

/// <summary>What the titles of a collection or a special add up to.</summary>
/// <param name="Certification">The age rating of the first title that has one</param>
public sealed record TitleSetFacts(
    int? FirstYear,
    int? LastYear,
    int DurationSeconds,
    string? Certification,
    List<HeadTag> Genres
);
