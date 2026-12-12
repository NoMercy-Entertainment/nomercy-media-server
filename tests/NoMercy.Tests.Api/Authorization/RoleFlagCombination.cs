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
using Xunit;
using static NoMercy.Tests.Api.Authorization.AuthorizationTestPrincipals;

namespace NoMercy.Tests.Api.Authorization;

/// <summary>One account holding one of the 16 settings of the Owner, Manage, Allowed and OpticalAccess flags.</summary>
public sealed class RoleFlagCombination
{
    public RoleFlagCombination(bool owner, bool manage, bool allowed, bool optical)
    {
        Guid userId = Guid.NewGuid();
        UserCache cache = new();
        cache.AddUser(
            new User
            {
                Id = userId,
                Owner = owner,
                Manage = manage,
                Allowed = allowed,
                OpticalAccess = optical,
                Name = "Test user",
                Email = "test@example.invalid",
            }
        );
        Policy = new MediaAuthorizationPolicy(cache);
        Users = cache.Users;
        Principal = PrincipalFor(userId);
    }

    public IMediaAuthorizationPolicy Policy { get; }

    public IReadOnlyList<User> Users { get; }

    public ClaimsPrincipal Principal { get; }

    public static TheoryData<bool, bool, bool, bool> AllFlags()
    {
        TheoryData<bool, bool, bool, bool> data = new();
        for (int bits = 0; bits < 16; bits++)
            data.Add((bits & 1) != 0, (bits & 2) != 0, (bits & 4) != 0, (bits & 8) != 0);

        return data;
    }
}
