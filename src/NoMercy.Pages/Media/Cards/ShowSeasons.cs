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

using NoMercy.Database.Queries.Titles;
using NoMercy.Database.Queries.TvShows;

namespace NoMercy.Pages.Media.Cards;

/// <summary>The seasons of a show with their episodes, and the episode the viewer watches next.</summary>
public sealed record ShowSeasons(
    List<SeasonRow> Seasons,
    List<EpisodeRow> Episodes,
    ContinueTarget? NextUp
);
