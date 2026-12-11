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

using System.Security.Claims;
using NoMercy.Authorization;
using NoMercy.PluginSdk.Abstractions;
using NoMercy.PluginSdk.Access;

namespace NoMercy.Api.Plugins;

/// <summary>
/// The caller a plugin is handed, built one way wherever the server hands one
/// over: a page, a search, a hub message. Built in each place by hand, the
/// copies drift, and a plugin then sees the same person as an owner on one
/// surface and a member on another.
/// </summary>
public static class PluginCallers
{
    /// <param name="user">Who is signed in, as the request or connection carries them.</param>
    /// <param name="access">What the access resolver decided for this plugin and this user.</param>
    /// <param name="acceptLanguage">The Accept-Language header, or nothing; English when empty.</param>
    /// <param name="surface">The surface asked for; an unknown one falls back to web.</param>
    /// <param name="owners">Decides who the owner is, the same way plugin access does.</param>
    public static PluginCaller For(
        ClaimsPrincipal? user,
        PluginAccess access,
        string? acceptLanguage,
        string? surface,
        IPluginAccessResolver owners
    ) =>
        new(
            new UserId(new Ulid(user.UserId())),
            user.UserName(),
            owners.IsOwner(user.UserId()) switch
            {
                true => PluginRole.Owner,
                false => PluginRole.Member,
            },
            access,
            acceptLanguage switch
            {
                { Length: > 0 } => acceptLanguage,
                _ => "en",
            },
            PluginSurface.IsKnown(surface) switch
            {
                true => surface!,
                false => PluginSurface.Web,
            }
        );
}
