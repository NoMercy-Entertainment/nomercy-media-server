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

using NoMercy.Database.Queries.Overview;

namespace NoMercy.Database.Queries.Titles;

/// <summary>Everything the hero of a collection or a special shows, for one viewer.</summary>
public sealed record TitleSetHead(
    OverviewCardRow Card,
    TitleSetFacts Facts,
    bool Liked,
    bool OnWatchList
);
