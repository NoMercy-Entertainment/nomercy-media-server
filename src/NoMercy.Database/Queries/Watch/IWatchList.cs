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

namespace NoMercy.Database.Queries.Watch;

/// <summary>The playable items of one title, in the order of the old playlist call.</summary>
public interface IWatchList
{
    /// <summary>How many items play; null where the old playlist call answers not found.</summary>
    Task<int?> Count(CancellationToken ct);

    /// <summary>Where the item sits, counted from 0; null when the playlist does not hold it.</summary>
    Task<int?> PlaceOf(int itemId, CancellationToken ct);

    /// <summary>The id of the item the playlist reports under this season and episode.</summary>
    Task<int?> Named(int season, int episode, CancellationToken ct);

    Task<List<WatchEntry>> Slice(int offset, int count, CancellationToken ct);
}
