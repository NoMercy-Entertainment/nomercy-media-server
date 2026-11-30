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

using Microsoft.Win32;

namespace NoMercy.Launcher.Services;

internal static class WindowsServiceProbe
{
    private const string ServiceName = "NoMercyMediaServer";

    public static bool IsInstalled()
    {
        if (!OperatingSystem.IsWindows())
            return false;

        try
        {
            using RegistryKey? key = Registry.LocalMachine.OpenSubKey(
                $@"SYSTEM\CurrentControlSet\Services\{ServiceName}",
                false
            );
            return key is not null;
        }
        catch
        {
            return false;
        }
    }
}
