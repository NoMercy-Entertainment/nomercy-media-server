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
/// <param name="IsRatedHere">Whether that rating is one of the viewer's own country</param>
/// <param name="AppSeconds">The length today's phone app shows: a collection's average movie, else the total</param>
/// <param name="Keywords">The keywords of the titles, each once, by name</param>
public sealed record TitleSetFacts(
    int? FirstYear,
    int? LastYear,
    int DurationSeconds,
    int AppSeconds,
    string? Certification,
    bool IsRatedHere,
    List<HeadTag> Genres,
    List<HeadTag> Keywords
);
