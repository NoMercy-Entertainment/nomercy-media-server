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

namespace NoMercy.Pages.Dashboard.Admin;

/// <summary>The state and totals of the latest reclaim scan, raw: bytes, counts and a UTC time.</summary>
public sealed record ReclaimSummary(
    string Status,
    DateTime? LastScannedAt,
    long TotalReclaimableBytes,
    int ItemCount,
    int PartialJunkCount,
    long TotalPartialJunkBytes
);
