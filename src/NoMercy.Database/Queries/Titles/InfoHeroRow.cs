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

/// <summary>Everything the hero of an info page shows, read in one go for the viewer.</summary>
public sealed record InfoHeroRow(TitleCardRow Title, TitleHeadFacts Facts, bool OnWatchList)
{
    /// <summary>Whether the viewer likes the title.</summary>
    public bool Liked => Facts.Favorite;
}
