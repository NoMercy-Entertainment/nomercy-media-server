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

using NoMercy.Kit;
using NoMercy.Kit.Own;
using NoMercy.Rune;

namespace NoMercy.Pages.Dashboard.Tables;

/// <summary>Builds the filter every dashboard page offers: a choice asks the slot again with { name: value }.</summary>
public static class TableFilter
{
    public static NMActivityFilter Of<TController>(
        string name,
        string slot,
        IEnumerable<ActivityOption> options,
        string? selected
    )
        where TController : PageController
    {
        NMActivityFilter filter = new NMActivityFilter()
            .WithId(name)
            .WithName(name)
            .WithOptions(options.ToList())
            .WithAction(UiActions.Ask<TController>(name, slot).Action);

        if (selected is not null)
            filter = filter.WithSelected(selected);

        return filter;
    }
}
