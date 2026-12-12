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
using Moq;
using Newtonsoft.Json.Linq;
using NoMercy.Api.Plugins;
using NoMercy.Authorization;
using NoMercy.PluginSdk.Abstractions;
using NoMercy.PluginSdk.Access;
using NoMercy.PluginSdk.Hub;
using NoMercy.Realtime;
using NoMercy.Realtime.Callers;
using NoMercy.Service.Realtime;
using Xunit;

namespace NoMercy.Tests.Api.Hubs;

[Trait("Category", "Unit")]
public class RealtimePluginRequestsTests
{
    private static readonly Guid UserId = Guid.NewGuid();
    private static readonly Ulid Plugin = Ulid.NewUlid();

    private readonly RealtimePluginRequests _requests;
    private PluginHubMessage? _routed;

    public RealtimePluginRequestsTests()
    {
        Mock<IPluginAccessResolver> access = new();
        access.Setup(a => a.Resolve(Plugin, UserId)).Returns(PluginAccess.Owned);
        Mock<IPluginHubRouter> router = new();
        router
            .Setup(r =>
                r.RouteAsync(
                    It.IsAny<Ulid>(),
                    It.IsAny<PluginHubMessage>(),
                    It.IsAny<IPluginHubClient>(),
                    It.IsAny<CancellationToken>()
                )
            )
            .Callback<Ulid, PluginHubMessage, IPluginHubClient, CancellationToken>(
                (_, message, _, _) => _routed = message
            )
            .ReturnsAsync(true);
        _requests = new(new(access.Object, router.Object), Mock.Of<IRealtimePublisher>());
    }

    private Task<bool> Send(JToken? payload)
    {
        ClaimsPrincipal user = new(
            new ClaimsIdentity([new(ClaimTypes.NameIdentifier, UserId.ToString())], "Test")
        );
        RealtimeCaller caller = RealtimeCaller.Member(
            UserId,
            "device-1",
            MediaRole.Owner.Keys,
            user: user
        );

        return _requests.Send(caller, "c-1", "plugin:x", Plugin.ToString(), "ping", payload);
    }

    [Theory]
    [InlineData("string", "\"hello\"")]
    [InlineData("bool", "true")]
    [InlineData("number", "7")]
    [InlineData("object", "{\"n\":1}")]
    [InlineData("array", "[1,2]")]
    [InlineData("null-token", null)]
    [InlineData("missing", null)]
    public async Task Send_WithAnyKindOfPayload_RoutesItAsTheSameJson(string kind, string? expected)
    {
        JToken? payload = kind switch
        {
            "string" => new JValue("hello"),
            "bool" => new JValue(true),
            "number" => new JValue(7),
            "object" => new JObject { ["n"] = 1 },
            "array" => new JArray(1, 2),
            "null-token" => JValue.CreateNull(),
            _ => null,
        };

        bool delivered = await Send(payload);

        string? routed = _routed!.Payload?.ToJsonString();
        delivered.Should().BeTrue();
        routed.Should().Be(expected);
    }
}
