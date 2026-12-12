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

using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.DependencyInjection;
using NoMercy.Authorization;
using NoMercy.Service.Authorization;
using NoMercy.Tests.Api.Infrastructure;
using Xunit;

namespace NoMercy.Tests.Api.Authorization;

/// <summary>The policy provider of the real host: the catalog keys are rights, the four legacy names stay plain policies.</summary>
[Trait("Category", "Authorization")]
public sealed class MediaPermissionPolicyProviderHostTests(NoMercyApiFactory factory)
    : IClassFixture<NoMercyApiFactory>
{
    private IAuthorizationPolicyProvider Provider =>
        factory.Services.GetRequiredService<IAuthorizationPolicyProvider>();

    [Fact]
    public void Host_UsesTheMediaPermissionPolicyProvider()
    {
        Provider.Should().BeOfType<MediaPermissionPolicyProvider>();
    }

    [Theory]
    [MemberData(nameof(LegacyNames))]
    public async Task Host_ServesALegacyName_AsAPlainPolicy(string name)
    {
        AuthorizationPolicy? policy = await Provider.GetPolicyAsync(name);

        policy.Should().NotBeNull();
        policy!.Requirements.OfType<MediaPermissionRequirement>().Should().BeEmpty();
    }

    [Fact]
    public async Task Host_ServesEveryCatalogKey_AsARightCheckOnThatKey()
    {
        List<string> wrong = [];
        foreach (string key in MediaPermissionCatalog.Keys)
        {
            AuthorizationPolicy? policy = await Provider.GetPolicyAsync(key);
            if (!RequiresOnly(policy, key))
                wrong.Add(key);
        }

        wrong.Should().BeEmpty();
    }

    private static bool RequiresOnly(AuthorizationPolicy? policy, string key)
    {
        if (policy is null)
            return false;

        List<MediaPermissionRequirement> rights = policy
            .Requirements.OfType<MediaPermissionRequirement>()
            .ToList();
        return rights.Count == 1 && rights[0].Key == key;
    }

    public static TheoryData<string> LegacyNames()
    {
        TheoryData<string> data = new();
        foreach (string name in LegacyPolicies.All)
            data.Add(name);

        return data;
    }
}
