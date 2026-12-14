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

namespace NoMercy.Pages.Dashboard.Actions;

/// <summary>Reads the value of a set-permission action: "name:on" or "name:off", split on the last colon.</summary>
public static class PermissionValue
{
    public const string Enabled = "on";
    public const string Disabled = "off";

    public static string Name(string value)
    {
        int colon = value.LastIndexOf(':');

        if (colon > 0 && IsSwitch(value[(colon + 1)..]))
            return value[..colon];

        throw RowKeys.NoValue();
    }

    public static bool IsOn(string value) => value.EndsWith(':' + Enabled, StringComparison.Ordinal);

    private static bool IsSwitch(string word) => word is Enabled or Disabled;
}
