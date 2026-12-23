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

/// <summary>The scalars of the hero, read in one SQL command: the card with its have and total, the facts without their lists, the rating, the like, the watch list and the watched state.</summary>
public sealed record HeroCore(
    TitleCardRow Title,
    TitleHeadFacts Facts,
    bool OnWatchList,
    bool Watched
);
