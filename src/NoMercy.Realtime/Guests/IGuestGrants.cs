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
using NoMercy.Realtime.Callers;

namespace NoMercy.Realtime.Guests;

/// <summary>
/// Reads a guest's party grant from its sign-in. The watch party fills it; with no grant source every guest is refused.
/// </summary>
public interface IGuestGrants
{
    RealtimeCaller? GuestOf(ClaimsPrincipal user);
}

internal sealed class NoGuestGrants : IGuestGrants
{
    public RealtimeCaller? GuestOf(ClaimsPrincipal user) => null;
}
