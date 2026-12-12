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

namespace NoMercy.Tests.Api.Authorization;

public static class AuthorizationTestPrincipals
{
    public static ClaimsPrincipal PrincipalFor(Guid userId) => PrincipalFor(userId.ToString());

    public static ClaimsPrincipal PrincipalFor(string subject)
    {
        List<Claim> claims = [new(ClaimTypes.NameIdentifier, subject)];
        return new(new ClaimsIdentity(claims, "TestScheme"));
    }
}
