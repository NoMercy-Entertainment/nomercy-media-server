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

using Microsoft.EntityFrameworkCore;
using NoMercy.Database;
using NoMercy.Database.Models.Libraries;
using NoMercy.Database.Queries.Inbox;
using NoMercy.MediaProcessing.Inbox;

namespace NoMercy.Data.Services;

/// <summary>Files an inbox item under a destination, in one context from load to save.</summary>
public sealed class InboxAssigner(
    IDbContextFactory<MediaContext> contextFactory,
    InboxRoutingService routingService
)
{
    /// <summary>Returns the assigned item, or null when no such item exists.</summary>
    public async Task<InboxItem?> AssignAsync(
        Ulid itemId,
        string detectedType,
        CandidateMatch match,
        InboxDestination destination,
        CancellationToken ct = default
    )
    {
        await using MediaContext context = await contextFactory.CreateDbContextAsync(ct);

        InboxItem? item = await InboxAssignmentQueries.FindTrackedAsync(context, itemId, ct);
        if (item is null)
            return null;

        item.DetectedType = detectedType;
        item.TargetLibraryId = destination.LibraryId;
        item.TargetFolderId = destination.FolderId;
        item.TargetProfileId = destination.ProfileId;

        await routingService.ExecuteAssignment(item, match, destination, context, ct);
        return item;
    }
}
