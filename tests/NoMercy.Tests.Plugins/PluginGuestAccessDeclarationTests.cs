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

using FluentAssertions;
using NoMercy.PluginSdk.Abstractions;
using Xunit;

namespace NoMercy.Tests.Plugins;

/// <summary>A plugin can ask for a guest right only from the named viewer-level set; owner and manager are never grantable.</summary>
public class PluginGuestAccessDeclarationTests
{
    private static PluginCapabilities Declaring(string value) =>
        new()
        {
            Grants =
            [
                new()
                {
                    Kind = PluginGrantKind.GuestAccess,
                    Value = value,
                    Reason = "Lets a friend watch along.",
                },
            ],
        };

    [Theory]
    [InlineData("owner")]
    [InlineData("manager")]
    [InlineData("moderator")]
    [InlineData("*")]
    public void Problems_GuestAccessAboveViewer_IsRefusedWithTheGrantableList(string value)
    {
        IReadOnlyList<string> problems = PluginGrantDeclarations.Problems(Declaring(value));

        problems
            .Should()
            .ContainSingle()
            .Which.Should()
            .Contain($"'{value}'")
            .And.Contain("playback.control");
    }

    [Theory]
    [InlineData("playback.read")]
    [InlineData("playback.control")]
    [InlineData("playback.start")]
    [InlineData("history.write")]
    public void Problems_ANamedViewerPermission_IsAccepted(string value)
    {
        PluginGrantDeclarations.Problems(Declaring(value)).Should().BeEmpty();
    }

    [Theory]
    [InlineData("owner", false)]
    [InlineData("*", false)]
    [InlineData("playback.control", true)]
    public void CanBeGranted_GuestAccess_FollowsTheNamedSet(string value, bool expected)
    {
        PluginGrantDeclarations
            .CanBeGranted(PluginGrantKind.GuestAccess, value)
            .Should()
            .Be(expected);
    }

    [Theory]
    [InlineData("Guest.Access", "*")]
    [InlineData("GUEST.ACCESS", "owner")]
    [InlineData("guest.access", "manager")]
    [InlineData("Guest.Access", "Playback.Control")]
    public void CanBeGranted_GuestAccessWithOtherCasing_FollowsTheSameNamedSet(
        string kind,
        string value
    )
    {
        PluginGrantDeclarations.CanBeGranted(kind, value).Should().BeFalse();
    }

    [Fact]
    public void CanBeGranted_AnotherKind_IsNotLimitedByTheGuestSet()
    {
        PluginGrantDeclarations
            .CanBeGranted(PluginGrantKind.NetworkHost, "example.org")
            .Should()
            .BeTrue();
    }

    [Fact]
    public void Grantable_Set_HoldsExactlyTheFourViewerPermissions()
    {
        GuestPermission
            .Grantable.Should()
            .BeEquivalentTo([
                "playback.read",
                "playback.control",
                "playback.start",
                "history.write",
            ]);
    }
}
