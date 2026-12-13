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
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.Logging;
using NoMercy.Authorization;
using NoMercy.Realtime;
using NoMercy.Realtime.Callers;
using NoMercy.Realtime.Devices;
using NoMercy.Realtime.Features;
using NoMercy.Realtime.Rooms;
using NoMercy.Rune.Realtime;
using NoMercy.Service.Authorization;
using NoMercy.Tests.Api.Infrastructure;
using Xunit;
using static NoMercy.Tests.Api.Authorization.AuthorizationTestPrincipals;

namespace NoMercy.Tests.Api.Authorization;

[Trait("Category", "Authorization")]
public sealed class RightsLogTests
{
    private const string TestEmail = "test@example.invalid";
    private const string TestName = "Test user";

    private static readonly Guid ViewerId = Guid.NewGuid();

    private static MediaAuthorizationPolicy BuildPolicy(ILogger<MediaAuthorizationPolicy> logger)
    {
        UserCache cache = new();
        cache.AddUser(
            new()
            {
                Id = ViewerId,
                Allowed = true,
                Name = TestName,
                Email = TestEmail,
            }
        );

        return new(cache, logger);
    }

    private static string Line(string decision, string key, Guid userId) =>
        $"Rights {decision} {key} for {userId}";

    [Fact]
    public void Holds_ForARightTheUserLacks_WritesADeniedLineAtInformation()
    {
        CapturingLogger<MediaAuthorizationPolicy> logger = new();

        BuildPolicy(logger).Holds(PrincipalFor(ViewerId), MediaPermissionKeys.UsersManage);

        logger
            .Entries.Should()
            .ContainSingle()
            .Which.Should()
            .BeEquivalentTo(
                new CapturedLog(
                    RightsLog.DeniedLevel,
                    Line(RightsLog.Denied, MediaPermissionKeys.UsersManage, ViewerId),
                    null
                )
            );
    }

    [Fact]
    public void Holds_ForARightTheUserHolds_WritesAnAllowedLineAtDebug()
    {
        CapturingLogger<MediaAuthorizationPolicy> logger = new();

        BuildPolicy(logger).Holds(PrincipalFor(ViewerId), MediaPermissionKeys.ServerInfo);

        logger
            .Entries.Should()
            .ContainSingle()
            .Which.Should()
            .BeEquivalentTo(
                new CapturedLog(
                    RightsLog.AllowedLevel,
                    Line(RightsLog.Allowed, MediaPermissionKeys.ServerInfo, ViewerId),
                    null
                )
            );
    }

    [Fact]
    public void Holds_Line_HoldsNoEmailOrName()
    {
        CapturingLogger<MediaAuthorizationPolicy> logger = new();

        BuildPolicy(logger).Holds(PrincipalFor(ViewerId), MediaPermissionKeys.ServerInfo);

        logger.Entries.Single().Message.Should().NotContain(TestEmail).And.NotContain(TestName);
    }

    [Fact]
    public async Task HandleAsync_WhenThePolicyThrows_WritesADeniedLineWithTheKeyAndUserId()
    {
        CapturingLogger<MediaPermissionHandler> logger = new();
        MediaPermissionHandler handler = new(new ThrowingPolicy(), logger);
        AuthorizationHandlerContext context = new(
            [new MediaPermissionRequirement(MediaPermissionKeys.ServerInfo)],
            PrincipalFor(ViewerId),
            null
        );

        await handler.HandleAsync(context);

        logger
            .Entries.Should()
            .Contain(entry =>
                entry.Level == RightsLog.DeniedLevel
                && entry.Message == Line(RightsLog.Denied, MediaPermissionKeys.ServerInfo, ViewerId)
            );
    }

    [Fact]
    public void CanJoin_ForARoomTheCallerHoldsNoRightFor_WritesADeniedLineWithTheKeyAndUserId()
    {
        CapturingLogger<RoomRights> logger = new();
        RealtimeCaller caller = RealtimeCaller.Member(ViewerId, null, new HashSet<string>());

        new RoomRights([], null, logger).CanJoin(caller, RoomNames.Server);

        logger
            .Entries.Should()
            .ContainSingle()
            .Which.Should()
            .BeEquivalentTo(
                new CapturedLog(
                    RightsLog.DeniedLevel,
                    Line(RightsLog.Denied, MediaPermissionKeys.ServerInfo, ViewerId),
                    null
                )
            );
    }

    [Fact]
    public void RefusalFor_ForARequestTheCallerMayMake_WritesAnAllowedLineWithTheKeyAndUserId()
    {
        CapturingLogger<RealtimeHub> logger = new();
        RealtimeCaller caller = RealtimeCaller.Member(
            ViewerId,
            null,
            new HashSet<string> { MediaPermissionKeys.PlaybackRead }
        );

        RequestRights.RefusalFor(caller, HelloEnvelope(), logger);

        logger
            .Entries.Should()
            .ContainSingle()
            .Which.Should()
            .BeEquivalentTo(
                new CapturedLog(
                    RightsLog.AllowedLevel,
                    Line(RightsLog.Allowed, MediaPermissionKeys.PlaybackRead, ViewerId),
                    null
                )
            );
    }

    [Fact]
    public void RefusalFor_ForARequestTheCallerMayNotMake_WritesADeniedLineWithTheKeyAndUserId()
    {
        CapturingLogger<RealtimeHub> logger = new();
        RealtimeCaller caller = RealtimeCaller.Member(ViewerId, null, new HashSet<string>());

        RequestRights.RefusalFor(caller, HelloEnvelope(), logger);

        logger
            .Entries.Should()
            .ContainSingle()
            .Which.Should()
            .BeEquivalentTo(
                new CapturedLog(
                    RightsLog.DeniedLevel,
                    Line(RightsLog.Denied, MediaPermissionKeys.PlaybackRead, ViewerId),
                    null
                )
            );
    }

    private static Envelope HelloEnvelope() =>
        new() { Topic = RoomNames.Device(Guid.NewGuid().ToString()), Event = DeviceEvents.Hello };

    private sealed class ThrowingPolicy : IMediaAuthorizationPolicy
    {
        public bool Holds(ClaimsPrincipal? principal, string key) =>
            throw new InvalidOperationException("The policy failed");
    }
}
