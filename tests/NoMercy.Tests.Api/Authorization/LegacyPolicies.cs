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

namespace NoMercy.Tests.Api.Authorization;

public static class LegacyPolicies
{
    public const string Owner = "Owner";
    public const string Moderator = "Moderator";
    public const string MediaAccess = "MediaAccess";
    public const string OpticalAccess = "OpticalAccess";

    public static readonly string[] All = [Owner, Moderator, MediaAccess, OpticalAccess];

    public static bool Allows(
        IMediaAuthorizationPolicy policy,
        ClaimsPrincipal principal,
        string legacyPolicy
    ) =>
        legacyPolicy switch
        {
            Owner => policy.IsOwner(principal),
            Moderator => policy.IsModerator(principal),
            MediaAccess => policy.IsAllowed(principal),
            OpticalAccess => policy.IsOpticalAccess(principal),
            _ => false,
        };
}
