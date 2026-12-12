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

namespace NoMercy.Authorization;

/// <summary>
/// Authorization decisions for media access. Code asks for one named right; only
/// <see cref="MediaRoleResolver"/> turns roles into rights.
/// </summary>
public interface IMediaAuthorizationPolicy
{
    /// <summary>Whether the caller's role bundle holds the named right.</summary>
    bool Holds(ClaimsPrincipal? principal, string key);

    /// <summary>Every right the caller's role bundle holds, resolved in one pass.</summary>
    IReadOnlySet<string> RightsOf(ClaimsPrincipal? principal) =>
        MediaPermissionCatalog
            .Keys.Where(key => Holds(principal, key))
            .ToHashSet(StringComparer.Ordinal);
}
