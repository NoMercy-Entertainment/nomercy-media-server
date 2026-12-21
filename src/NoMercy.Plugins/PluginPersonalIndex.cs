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

namespace NoMercy.PluginSdk;

/// <summary>
/// The marketplace index of the listings shared with this server's owner.
/// Both are read per refresh: the address carries the server's id and the
/// token is the owner's, which changes when it renews.
/// </summary>
/// <param name="Address">Where the personal index is served.</param>
/// <param name="BearerToken">The owner's access token, or null when the server holds none.</param>
public sealed record PluginPersonalIndex(Func<Uri> Address, Func<string?> BearerToken);
