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

using NoMercyQueue.Core.Interfaces;

namespace NoMercy.Pages.Dashboard.Tables;

/// <summary>How many rows a dashboard table lists at most.</summary>
public sealed class DashboardTableSettings(IConfigurationStore configurationStore)
{
    public const string RowLimitKey = "dashboard.table.row_limit";

    public const int DefaultRowLimit = 500;
    private const int MinRowLimit = 1;
    private const int MaxRowLimit = 5000;

    public int RowLimit =>
        (
            int.TryParse(configurationStore.GetValue(RowLimitKey), out int parsed)
            && parsed is >= MinRowLimit and <= MaxRowLimit
        ) switch
        {
            true => parsed,
            false => DefaultRowLimit,
        };
}
