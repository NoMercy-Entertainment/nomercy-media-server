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

namespace NoMercy.Data.Repositories;

/// <summary>
/// The watched mark of a title. For a show, <see cref="PlayCount"/> is the number of times
/// every episode with a file was finished; it is 0 while any such episode is unwatched.
/// </summary>
public sealed record WatchStatus(bool Watched, int PlayCount, DateTime? LastWatchedAt);

public interface IWatchHistoryRepository
{
    Task<WatchStatus> GetStatusAsync(
        Guid userId,
        string type,
        int? intId,
        Ulid? ulidId,
        CancellationToken ct = default
    );

    /// <summary>
    /// Marks a title watched the way the Seen button does: adds a history row for every
    /// file that has none, and never touches the resume point. Returns the rows added;
    /// null when the type is not a movie or show, or the title does not exist.
    /// </summary>
    Task<int?> MarkSeenAsync(
        Guid userId,
        string type,
        int intId,
        CancellationToken ct = default
    );

    /// <summary>Removes every history row of a title for the user. Returns the rows removed.</summary>
    Task<int> ClearSeenAsync(
        Guid userId,
        string type,
        int? intId,
        Ulid? ulidId,
        CancellationToken ct = default
    );
}
