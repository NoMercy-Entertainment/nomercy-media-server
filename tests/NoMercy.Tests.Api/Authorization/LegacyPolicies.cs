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
using NoMercy.Database.Models.Users;

namespace NoMercy.Tests.Api.Authorization;

public static class LegacyPolicies
{
    public const string Owner = "Owner";
    public const string Moderator = "Moderator";
    public const string MediaAccess = "MediaAccess";
    public const string OpticalAccess = "OpticalAccess";

    public static readonly string[] All = [Owner, Moderator, MediaAccess, OpticalAccess];

    public static bool Allows(
        IReadOnlyList<User> users,
        ClaimsPrincipal principal,
        string legacyPolicy
    )
    {
        Guid userId = principal.UserId();
        bool isOwner = users.FirstOrDefault(user => user.Owner)?.Id == userId;
        bool isModerator = isOwner || users.Any(user => user.Manage && user.Id == userId);

        return legacyPolicy switch
        {
            Owner => isOwner,
            Moderator => isModerator,
            MediaAccess => isOwner || users.Any(user => user.Allowed && user.Id == userId),
            OpticalAccess => isModerator
                || users.Any(user => user.OpticalAccess && user.Id == userId),
            _ => false,
        };
    }
}
