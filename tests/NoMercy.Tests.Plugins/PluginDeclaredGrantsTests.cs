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
using NoMercy.Events;
using NoMercy.Events.Plugins;
using NoMercy.PluginSdk;
using NoMercy.PluginSdk.Abstractions;
using NoMercy.PluginSdk.Capabilities;
using Xunit;

namespace NoMercy.Tests.Plugins;

/// <summary>
/// What a manifest may list for the owner to grant in the one approval, and
/// what the server does with the list afterwards.
/// </summary>
public class PluginDeclaredGrantsTests
{
    private static string ManifestWith(string grantsJson) =>
        $$"""
            {
              "id": "01J9ZK5V8Y0000000000000020",
              "name": "Example",
              "description": "Example.",
              "version": "1.0.0",
              "targetAbi": "13.1",
              "assembly": "Example.dll",
              "capabilities": { "rest": true, "grants": {{grantsJson}} }
            }
            """;

    [Fact]
    public void Parse_ListedGrants_KeepKindValueAndReason()
    {
        PluginManifest manifest = PluginManifestParser.Parse(
            ManifestWith(
                """[{ "kind": "capability.media.proxy", "value": "*", "reason": "Plays radio streams." }]"""
            )
        );

        PluginGrantDeclaration listed = manifest
            .Capabilities!.Grants.Should()
            .ContainSingle()
            .Which;
        listed.Kind.Should().Be("capability.media.proxy");
        listed.Value.Should().Be("*");
        listed.Reason.Should().Be("Plays radio streams.");
    }

    [Fact]
    public void Parse_NoGrantsList_MeansNone()
    {
        PluginManifest manifest = PluginManifestParser.Parse(ManifestWith("[]"));

        manifest.Capabilities!.Grants.Should().BeEmpty();
    }

    [Theory]
    [InlineData("""[{ "kind": "teleport", "value": "x", "reason": "r" }]""")]
    [InlineData("""[{ "kind": "", "value": "x", "reason": "r" }]""")]
    [InlineData("""[{ "kind": "network.host", "value": " ", "reason": "r" }]""")]
    [InlineData("""[{ "kind": "capability.not.a.thing", "value": "x", "reason": "r" }]""")]
    public void Parse_UnknownOrEmptyKindOrValue_IsRefusedAndNamesTheField(string grantsJson)
    {
        Action parse = () => PluginManifestParser.Parse(ManifestWith(grantsJson));

        parse.Should().Throw<InvalidOperationException>().WithMessage("*capabilities.grants*");
    }

    [Theory]
    [InlineData(PluginGrantKind.NetworkHost, "tracker.example")]
    [InlineData(PluginGrantKind.PlayerSource, "radio.example")]
    [InlineData(PluginGrantKind.LibraryWrite, "*")]
    [InlineData("capability.media.proxy", "*")]
    public void Parse_EveryKindARuntimeRequestCanUse_IsAccepted(string kind, string value)
    {
        PluginManifest manifest = PluginManifestParser.Parse(
            ManifestWith($$"""[{ "kind": "{{kind}}", "value": "{{value}}", "reason": "r" }]""")
        );

        manifest.Capabilities!.Grants.Should().ContainSingle();
    }

    private static PluginCapabilities Listing(params (string Kind, string Value)[] grants) =>
        new()
        {
            Rest = true,
            Grants =
            [
                .. grants.Select(grant => new PluginGrantDeclaration
                {
                    Kind = grant.Kind,
                    Value = grant.Value,
                    Reason = "r",
                }),
            ],
        };

    [Fact]
    public void HasWidened_AnUpdateListingTheSame_IsFalse()
    {
        PluginCapabilities consented = Listing(("network.host", "a.example"));

        PluginCapabilityGuard
            .HasWidened(consented, Listing(("NETWORK.HOST", "A.example")))
            .Should()
            .BeFalse();
    }

    [Fact]
    public void HasWidened_AnUpdateListingLess_IsFalse()
    {
        PluginCapabilities consented = Listing(
            ("network.host", "a.example"),
            ("player.source", "*")
        );

        PluginCapabilityGuard
            .HasWidened(consented, Listing(("network.host", "a.example")))
            .Should()
            .BeFalse();
    }

    [Fact]
    public void HasWidened_AnUpdateListingMore_IsTrue()
    {
        PluginCapabilities consented = Listing(("network.host", "a.example"));

        PluginCapabilityGuard
            .HasWidened(consented, Listing(("network.host", "a.example"), ("player.source", "*")))
            .Should()
            .BeTrue();
    }

    [Fact]
    public void HasWidened_AnApprovalFromBeforeTheListExisted_AsksForTheNewList()
    {
        PluginCapabilityGuard
            .HasWidened(new() { Rest = true }, Listing(("player.source", "*")))
            .Should()
            .BeTrue();
    }

    [Fact]
    public void IsBaseline_AManifestThatListsGrants_IsNotBaseline()
    {
        InMemoryConsentStore store = new();
        PluginConsentService consent = new(store);

        consent
            .IsBaseline(new() { Grants = [new() { Kind = "network.host", Value = "a.example" }] })
            .Should()
            .BeFalse();
    }

    private static (
        PluginGrants Grants,
        IPluginGrantStore Store,
        List<PluginGrantRequestedEvent> Sent
    ) Build(Ulid pluginId)
    {
        IPluginGrantStore store = TestPluginPlatform.GrantStore();
        InMemoryEventBus bus = new();
        List<PluginGrantRequestedEvent> sent = [];
        bus.Subscribe<PluginGrantRequestedEvent>(
            (@event, _) =>
            {
                sent.Add(@event);
                return Task.CompletedTask;
            }
        );

        return (new(pluginId, store, bus), store, sent);
    }

    [Fact]
    public async Task RequestAsync_ANewRequest_IsStoredAndAnnouncedOnce()
    {
        Ulid pluginId = Ulid.NewUlid();
        (PluginGrants grants, IPluginGrantStore store, List<PluginGrantRequestedEvent> sent) =
            Build(pluginId);

        await grants.RequestAsync("player.source", "radio.example", "Plays radio.");

        store.PendingRequests().Should().ContainSingle();
        PluginGrantRequestedEvent @event = sent.Should().ContainSingle().Which;
        @event.PluginId.Should().Be(pluginId.ToString());
        @event.Kind.Should().Be("player.source");
        @event.Value.Should().Be("radio.example");
    }

    [Fact]
    public async Task RequestAsync_TheSameRequestAgain_AnnouncesNothing()
    {
        Ulid pluginId = Ulid.NewUlid();
        (PluginGrants grants, _, List<PluginGrantRequestedEvent> sent) = Build(pluginId);

        await grants.RequestAsync("player.source", "radio.example", "Plays radio.");
        await grants.RequestAsync("PLAYER.SOURCE", "Radio.Example", "Plays radio.");

        sent.Should().HaveCount(1);
    }

    [Fact]
    public async Task RequestAsync_SomethingAlreadyApproved_AddsNoPendingRequestAndAnnouncesNothing()
    {
        Ulid pluginId = Ulid.NewUlid();
        (PluginGrants grants, IPluginGrantStore store, List<PluginGrantRequestedEvent> sent) =
            Build(pluginId);
        store.Grant(pluginId, "capability.media.proxy", PluginGrant.Everything);

        await grants.RequestAsync("capability.media.proxy", "stream.example", "Plays radio.");

        store.PendingRequests().Should().BeEmpty();
        sent.Should().BeEmpty();
    }
}
