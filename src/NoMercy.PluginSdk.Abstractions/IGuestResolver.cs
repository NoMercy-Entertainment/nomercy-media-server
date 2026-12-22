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

namespace NoMercy.PluginSdk.Abstractions;

/// <summary>
/// A plugin's answer to "is this signed-in person my guest?". The host asks only a plugin
/// that holds a consented <see cref="PluginGrantKind.GuestAccess"/> grant.
/// </summary>
public interface IGuestResolver : IPlugin
{
    /// <summary>The guest ticket for this account, or null when the plugin does not know it.</summary>
    GuestTicket? Resolve(Guid subject);
}

/// <summary>One guest's grant and the guest group it joins. Both are the plugin's own ids.</summary>
public sealed record GuestTicket(string GrantId, string GroupId);
