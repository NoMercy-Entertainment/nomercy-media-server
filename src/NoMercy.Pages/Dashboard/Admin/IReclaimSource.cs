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

/// <summary>The result of the latest reclaim scan. The server implements it; a page never starts a scan or touches a file.</summary>
public interface IReclaimSource
{
    /// <summary>The items of the latest scan in scan order; empty before the first scan.</summary>
    IReadOnlyList<ReclaimRow> Items();

    /// <summary>The state of the scan service and the totals of the latest scan; zero totals before the first scan.</summary>
    ReclaimSummary Summary();
}
