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
/// Authorization policy decisions for media access, replacing the static
/// IsOwner/IsModerator/IsAllowed methods on ClaimsPrincipalExtensions.
/// </summary>
public interface IMediaAuthorizationPolicy
{
    bool IsOwner(ClaimsPrincipal? principal);
    bool IsModerator(ClaimsPrincipal? principal);
    bool IsAllowed(ClaimsPrincipal? principal);

    /// <summary>
    /// Read-only optical-drive access — probing discs, browsing titles,
    /// watching live. A household member can hold this without full
    /// library access (<see cref="IsAllowed"/>), and moderators/the owner
    /// always have it implicitly.
    /// </summary>
    bool IsOpticalAccess(ClaimsPrincipal? principal);

    /// <summary>Whether the caller's role bundle holds the named right. A policy without bundles holds nothing.</summary>
    bool Holds(ClaimsPrincipal? principal, string key) => false;

    /// <summary>Every right the caller's role bundle holds, resolved in one pass.</summary>
    IReadOnlySet<string> RightsOf(ClaimsPrincipal? principal) =>
        MediaPermissionCatalog
            .Keys.Where(key => Holds(principal, key))
            .ToHashSet(StringComparer.Ordinal);
}
