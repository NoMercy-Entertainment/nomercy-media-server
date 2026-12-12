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

using System.Reflection;
using Microsoft.AspNetCore.Authorization;
using NoMercy.Api.Controllers.V1.Dashboard.Plugins;
using NoMercy.Realtime;
using Xunit;

namespace NoMercy.Tests.Api.Guests;

/// <summary>The policy that lets a guest in is on the realtime hub and nowhere else.</summary>
public sealed class GuestOrMemberUseTests
{
    private static bool UsesGuestPolicy(ICustomAttributeProvider member) =>
        member
            .GetCustomAttributes(typeof(AuthorizeAttribute), true)
            .Cast<AuthorizeAttribute>()
            .Any(attribute => attribute.Policy == RealtimePolicies.GuestOrMember);

    private static IEnumerable<Type> TypesUsingGuestPolicy(Assembly assembly) =>
        assembly
            .GetTypes()
            .Where(type =>
                UsesGuestPolicy(type)
                || type.GetMethods(
                        BindingFlags.Public
                            | BindingFlags.NonPublic
                            | BindingFlags.Instance
                            | BindingFlags.Static
                            | BindingFlags.DeclaredOnly
                    )
                    .Any(UsesGuestPolicy)
            );

    [Fact]
    public void RealtimeHub_CarriesTheGuestOrMemberPolicy()
    {
        UsesGuestPolicy(typeof(RealtimeHub)).Should().BeTrue();
    }

    [Fact]
    public void ApiAndRealtimeAssemblies_UseTheGuestOrMemberPolicyOnTheRealtimeHubOnly()
    {
        IEnumerable<Type> users = TypesUsingGuestPolicy(typeof(PluginController).Assembly)
            .Concat(TypesUsingGuestPolicy(typeof(RealtimeHub).Assembly));

        users.Should().Equal(typeof(RealtimeHub));
    }
}
