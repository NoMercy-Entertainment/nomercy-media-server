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

namespace NoMercy.NmSystem.Configuration;

/// <summary>
/// Turns the startup repair of old fonts.json files on. It is off by default: only
/// NOMERCY_FONT_REPAIR=true (or 1) lets it read or write library files.
/// </summary>
public static class FontManifestRepairSwitch
{
    public const string VariableName = "NOMERCY_FONT_REPAIR";

    public static bool IsEnabled =>
        Environment.GetEnvironmentVariable(VariableName) is { } value
        && (value.Equals("true", StringComparison.OrdinalIgnoreCase) || value == "1");
}
