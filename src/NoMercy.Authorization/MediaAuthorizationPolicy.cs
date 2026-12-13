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
using Microsoft.Extensions.Logging;
using NoMercy.Database.Models.Users;

namespace NoMercy.Authorization;

public class MediaAuthorizationPolicy(
    IUserCache userCache,
    ILogger<MediaAuthorizationPolicy>? logger = null
) : IMediaAuthorizationPolicy
{
    public bool Holds(ClaimsPrincipal? principal, string key) =>
        RightsLog.Write(
            logger,
            MediaRoleResolver.Holds(
                userCache.GetUser(principal.UserId()),
                IsServerOwner(principal),
                key
            ),
            key,
            principal.UserId()
        );

    public IReadOnlySet<string> RightsOf(ClaimsPrincipal? principal) =>
        MediaRoleResolver
            .RolesOf(userCache.GetUser(principal.UserId()), IsServerOwner(principal))
            .SelectMany(role => role.Keys)
            .ToHashSet(StringComparer.Ordinal);

    private bool IsServerOwner(ClaimsPrincipal? principal)
    {
        User? owner = userCache.Users.FirstOrDefault(u => u.Owner);
        return owner is not null && principal?.UserId() == owner.Id;
    }
}
