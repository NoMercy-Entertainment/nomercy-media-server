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

using NoMercy.Pages.Dashboard.Actions;
using NoMercy.PluginSdk.Offline;

namespace NoMercy.Api.DashboardWrites;

/// <summary>Offline mode for a server that never reaches NoMercy: the owner's setting, shared by the old route and the page.</summary>
public class PluginOfflineWrites : IPluginOfflineWrites
{
    public (bool Enabled, int BundleValidityDays) Mode()
    {
        PluginOfflineMode mode = PluginOfflineMode.Load();

        return (mode.Enabled, mode.BundleValidityDays);
    }

    public PluginWrite SetMode(bool enabled, int bundleValidityDays)
    {
        if (bundleValidityDays < 1)
            return PluginWrite.Invalid(
                "A bundle has to be good for at least one day, or importing one does nothing."
            );

        new PluginOfflineMode(enabled, bundleValidityDays).Save();

        return PluginWrite.Done("Offline mode saved");
    }
}
