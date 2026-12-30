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

using Microsoft.Extensions.Logging;
using NoMercy.Database;
using NoMercy.Database.Queries.Music;

namespace NoMercy.MediaProcessing.Music;

/// <summary>
/// Marks Track rows whose file is gone as unavailable and removes them once the grace
/// period has passed. A row a user holds in a playlist or likes is marked but never
/// removed.
/// </summary>
public class MissingTrackPruner(MediaContext mediaContext, ILogger logger)
{
    public static readonly TimeSpan GracePeriod = TimeSpan.FromDays(30);

    public Task<int> MarkMissingAsync(
        IReadOnlyCollection<Guid> trackIds,
        DateTime nowUtc,
        CancellationToken cancellationToken = default
    ) =>
        MissingTrackEdits.SetMissingTimeAsync(
            context: mediaContext,
            trackIds: trackIds,
            marker: nowUtc,
            ct: cancellationToken
        );

    public Task<int> ClearMissingAsync(
        IReadOnlyCollection<Guid> trackIds,
        CancellationToken cancellationToken = default
    ) =>
        MissingTrackEdits.SetMissingTimeAsync(
            context: mediaContext,
            trackIds: trackIds,
            marker: null,
            ct: cancellationToken
        );

    /// <summary>Removes the rows a user does not hold; returns (removed, kept).</summary>
    public async Task<(int Removed, int Kept)> RemoveUnheldAsync(
        IReadOnlyCollection<Guid> trackIds,
        CancellationToken cancellationToken = default
    )
    {
        if (trackIds.Count == 0)
            return (0, 0);

        HashSet<Guid> heldByUsers = await MissingTrackQueries.UserHeldAsync(
            mediaContext,
            trackIds,
            cancellationToken
        );
        List<Guid> removable = [.. trackIds.Where(id => !heldByUsers.Contains(id))];

        if (removable.Count > 0)
            await MissingTrackEdits.RemoveAsync(mediaContext, removable, cancellationToken);

        logger.LogInformation(
            "Removed {Removed} track row(s) missing past the grace period; kept {Kept} that a playlist or like still holds",
            removable.Count,
            heldByUsers.Count
        );

        return (removable.Count, heldByUsers.Count);
    }
}
