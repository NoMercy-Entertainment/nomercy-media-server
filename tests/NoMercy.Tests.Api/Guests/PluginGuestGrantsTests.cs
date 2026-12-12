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
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using NoMercy.PluginSdk;
using NoMercy.PluginSdk.Abstractions;
using NoMercy.PluginSdk.Capabilities;
using NoMercy.Realtime.Callers;
using NoMercy.Service.Realtime;
using NoMercy.Storage;
using NoMercy.Storage.Drivers.Local;
using Xunit;

namespace NoMercy.Tests.Api.Guests;

[Trait("Category", "Authorization")]
public sealed class PluginGuestGrantsTests : IDisposable
{
    private static readonly Guid Friend = Guid.Parse("00000000-0000-4000-8000-000000000011");
    private static readonly Ulid PluginId = Ulid.NewUlid();

    private readonly string _directory = Path.Combine(
        Path.GetTempPath(),
        $"nm-guest-grants-{Guid.NewGuid():N}"
    );
    private readonly Mock<IPluginManager> _plugins = new();
    private readonly IPluginGrantStore _store;
    private readonly Mock<IGuestResolver> _resolver = new();

    public PluginGuestGrantsTests()
    {
        IStorageDriver driver = new LocalStorageDriver();
        _store = new ConfigPluginGrantStore(
            new PluginConfiguration(_directory, new LocalStorage(driver, new([_directory], driver)))
        );
        _resolver.SetupGet(resolver => resolver.Id).Returns(PluginId);
        _resolver
            .Setup(resolver => resolver.Resolve(Friend))
            .Returns(new GuestTicket("friend-1", "party-7"));
        _plugins
            .Setup(plugins => plugins.GetPluginsOfType<IGuestResolver>())
            .Returns(new[] { _resolver.Object });
    }

    public void Dispose()
    {
        if (Directory.Exists(_directory))
            Directory.Delete(_directory, true);
    }

    private PluginGuestGrants Grants() =>
        new(_plugins.Object, _store, NullLogger<PluginGuestGrants>.Instance);

    private void Consent(string kind, string value) => _store.Grant(PluginId, kind, value);

    private static ClaimsPrincipal Principal(Guid subject) =>
        new(
            new ClaimsIdentity(
                [new Claim(ClaimTypes.NameIdentifier, subject.ToString())],
                "TestScheme"
            )
        );

    [Fact]
    public void GuestOf_WithoutAConsentedGrant_ReturnsNullAndNeverAsksThePlugin()
    {
        RealtimeCaller? guest = Grants().GuestOf(Principal(Friend));

        guest.Should().BeNull();
        _resolver.Verify(resolver => resolver.Resolve(It.IsAny<Guid>()), Times.Never);
    }

    [Fact]
    public void GuestOf_WithAConsentedPlaybackControl_HoldsExactlyThatPermission()
    {
        Consent(PluginGrantKind.GuestAccess, "playback.control");

        RealtimeCaller? guest = Grants().GuestOf(Principal(Friend));

        guest.Should().NotBeNull();
        guest!.IsGuest.Should().BeTrue();
        guest.Permissions.Should().BeEquivalentTo(["playback.control"]);
        guest.GrantId.Should().Be($"{PluginId}:friend-1");
        guest.PartyId.Should().Be("party-7");
    }

    [Fact]
    public void GuestOf_WithTwoConsentedGrants_HoldsBothAndNothingElse()
    {
        Consent(PluginGrantKind.GuestAccess, "playback.read");
        Consent(PluginGrantKind.GuestAccess, "history.write");

        RealtimeCaller? guest = Grants().GuestOf(Principal(Friend));

        guest!.Permissions.Should().BeEquivalentTo(["playback.read", "history.write"]);
    }

    [Theory]
    [InlineData("owner")]
    [InlineData("manager")]
    [InlineData("*")]
    [InlineData("Playback.Control")]
    public void GuestOf_WhenTheStoreHoldsAnUngrantableValue_IsStillNoGuest(string value)
    {
        Consent(PluginGrantKind.GuestAccess, value);

        Grants().GuestOf(Principal(Friend)).Should().BeNull();
    }

    [Fact]
    public void GuestOf_WithAWildcardAndOneNamedPermission_HoldsOnlyTheNamedOne()
    {
        Consent(PluginGrantKind.GuestAccess, PluginGrant.Everything);
        Consent(PluginGrantKind.GuestAccess, "playback.read");

        Grants().GuestOf(Principal(Friend))!.Permissions.Should().BeEquivalentTo(["playback.read"]);
    }

    [Fact]
    public void GuestOf_WhenTheKindIsStoredWithOtherCasing_StillCountsTheNamedPermission()
    {
        Consent("Guest.Access", "playback.control");

        Grants()
            .GuestOf(Principal(Friend))!
            .Permissions.Should()
            .BeEquivalentTo(["playback.control"]);
    }

    [Fact]
    public void GuestOf_WhenTheConsentIsForAnotherKind_IsNoGuest()
    {
        Consent(PluginGrantKind.NetworkHost, "playback.control");

        Grants().GuestOf(Principal(Friend)).Should().BeNull();
    }

    [Fact]
    public void GuestOf_WhenThePluginDoesNotKnowTheAccount_IsNoGuest()
    {
        Consent(PluginGrantKind.GuestAccess, "playback.control");

        Grants()
            .GuestOf(Principal(Guid.Parse("00000000-0000-4000-8000-000000000012")))
            .Should()
            .BeNull();
    }

    [Fact]
    public void GuestOf_WhenThePluginThrows_IsNoGuest()
    {
        Consent(PluginGrantKind.GuestAccess, "playback.control");
        _resolver
            .Setup(resolver => resolver.Resolve(Friend))
            .Throws(new InvalidOperationException("plugin failed"));

        Grants().GuestOf(Principal(Friend)).Should().BeNull();
    }

    [Fact]
    public void GuestOf_WhenThePluginAnswersWithAnEmptyGrantId_IsNoGuest()
    {
        Consent(PluginGrantKind.GuestAccess, "playback.control");
        _resolver
            .Setup(resolver => resolver.Resolve(Friend))
            .Returns(new GuestTicket("", "party-7"));

        Grants().GuestOf(Principal(Friend)).Should().BeNull();
    }

    [Fact]
    public void GuestOf_ForAnAccountWithoutASubject_IsNoGuest()
    {
        Consent(PluginGrantKind.GuestAccess, "playback.control");

        Grants().GuestOf(new ClaimsPrincipal(new ClaimsIdentity("TestScheme"))).Should().BeNull();
    }
}
