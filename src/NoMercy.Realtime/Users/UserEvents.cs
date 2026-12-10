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

namespace NoMercy.Realtime.Users;

/// <summary>The events of a user room ("user:&lt;id&gt;") that clients send.</summary>
public static class UserEvents
{
    /// <summary>One synced setting, { name, value }, with the value raw (string, number or boolean).</summary>
    public const string SettingChanged = "setting.changed";
}
