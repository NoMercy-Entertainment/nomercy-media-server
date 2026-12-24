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

namespace NoMercy.Database.Queries.Playlists;

/// <summary>One item of a list: the card of its title and what a row says beside it.</summary>
public sealed record ListItemRow
{
    public required Ulid Id { get; init; }

    /// <summary>The movie, show, episode or special; a file of it can play when it has items.</summary>
    public required OverviewCardRow Card { get; init; }

    public DateTime? Released { get; init; }

    /// <summary>The length of the newest file of a movie or an episode; 0 without one.</summary>
    public int DurationSeconds { get; init; }

    /// <summary>Set only on an episode.</summary>
    public EpisodePlace? Episode { get; init; }
}
