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

namespace NoMercy.Authorization;

/// <summary>The groups a client lists named rights under.</summary>
public static class MediaPermissionCategory
{
    public const string Playback = "playback";
    public const string Library = "library";
    public const string Server = "server";
    public const string Encoding = "encoding";
    public const string Users = "users";
    public const string Plugins = "plugins";
    public const string Optical = "optical";
}
