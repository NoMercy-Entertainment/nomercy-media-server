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

using NoMercy.Database.Models.Users;

namespace NoMercy.Authorization;

/// <summary>Turns the user flags the old rules read into role bundles. No flag set is a guest.</summary>
public static class MediaRoleResolver
{
    public static IReadOnlyList<MediaRole> RolesOf(User? user, bool isOwner)
    {
        if (isOwner)
            return [MediaRole.Owner];

        List<MediaRole> roles = [];
        if (user?.Manage == true)
            roles.Add(MediaRole.Manager);
        if (user?.Allowed == true)
            roles.Add(MediaRole.Viewer);
        if (user?.OpticalAccess == true)
            roles.Add(MediaRole.OpticalAddOn);

        if (roles.Count == 0)
            roles.Add(MediaRole.Guest);

        return roles;
    }

    public static bool Holds(User? user, bool isOwner, string key) =>
        RolesOf(user, isOwner).Any(role => role.Holds(key));
}
