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

using NoMercy.MediaProcessing.Reclaim;
using NoMercy.Pages.Dashboard.Admin;

namespace NoMercy.Service.Dashboard;

/// <summary>The same items as the old reclaim endpoint: it reads the latest scan of the same service.</summary>
public sealed class ReclaimSource(IReclaimScanService scans) : IReclaimSource
{
    public IReadOnlyList<ReclaimRow> Items() => [.. (scans.Latest?.Items ?? []).Select(RowOf)];

    public ReclaimSummary Summary() =>
        new(
            scans.State.ToString(),
            scans.LastScannedAt?.UtcDateTime,
            scans.Latest?.TotalReclaimableBytes ?? 0,
            scans.Latest?.Items.Count ?? 0,
            scans.Latest?.PartialJunk.Count ?? 0,
            scans.Latest?.TotalPartialJunkBytes ?? 0
        );

    public static ReclaimRow RowOf(ReclaimableItem item) =>
        new(
            item.Id,
            item.Title,
            item.MediaType,
            item.Folder,
            item.ServedCopy,
            item.Kind.ToString(),
            item.TargetPaths.Count,
            item.ReclaimableBytes
        );
}
