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

using Xunit;

namespace NoMercy.Tests.Api.Authorization;

[Trait("Category", "Authorization")]
public sealed class ApiControllerRightParityTests
{
    private static string LegacyPolicyOf(ApiPolicySite site) =>
        ControllerLegacyPolicySites.PolicyBySite.GetValueOrDefault(site.Name, "");

    [Fact]
    public void PolicySites_AreExactlyTheSitesOfTheLegacyTable()
    {
        ApiControllerActions
            .PolicySites.Select(site => site.Name)
            .Should()
            .BeEquivalentTo(ControllerLegacyPolicySites.PolicyBySite.Keys);
    }

    [Theory]
    [MemberData(nameof(RoleFlagCombination.AllFlags), MemberType = typeof(RoleFlagCombination))]
    public void EverySite_AdmitsExactlyWhoItsLegacyPolicyAdmitted(
        bool owner,
        bool manage,
        bool allowed,
        bool optical
    )
    {
        RoleFlagCombination account = new(owner, manage, allowed, optical);

        List<string> changed = ApiControllerActions
            .PolicySites.Where(site =>
                account.Policy.Holds(account.Principal, site.Policy)
                != LegacyPolicies.Allows(account.Policy, account.Principal, LegacyPolicyOf(site))
            )
            .Select(site => $"{site.Name} ({LegacyPolicyOf(site)} -> {site.Policy})")
            .Order(StringComparer.Ordinal)
            .ToList();

        changed.Should().BeEmpty();
    }

    [Fact]
    public void EveryRight_IsUsedByActionsOfOneLegacyPolicy()
    {
        List<string> mixed = ApiControllerActions
            .PolicySites.GroupBy(site => site.Policy)
            .Where(group => group.Select(LegacyPolicyOf).Distinct().Count() > 1)
            .Select(group => group.Key)
            .Order(StringComparer.Ordinal)
            .ToList();

        mixed.Should().BeEmpty();
    }
}
