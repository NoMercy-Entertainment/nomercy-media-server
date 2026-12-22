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
using NoMercy.Authorization;
using NoMercy.Database.Models.Users;
using NoMercy.PluginSdk.Abstractions;
using NoMercy.Realtime.Callers;
using NoMercy.Realtime.Guests;
using NoMercy.Realtime.Rooms;
using NoMercy.Tests.Realtime.Fakes;
using Xunit;

namespace NoMercy.Tests.Realtime.Rooms;

[Trait("Category", "Unit")]
public sealed class RoomRightsParityTests
{
    private const string DeviceId = "device-1";

    public enum Tier
    {
        Nobody,
        Viewer,
        Manager,
        Owner,
    }

    private static readonly Guid OwnerId = Guid.NewGuid();
    private static readonly Guid ManagerViewerId = Guid.NewGuid();
    private static readonly Guid ViewerId = Guid.NewGuid();
    private static readonly Guid ManagerOnlyId = Guid.NewGuid();
    private static readonly Guid OpticalOnlyId = Guid.NewGuid();
    private static readonly Guid NoFlagsId = Guid.NewGuid();
    private static readonly Guid ViewerOpticalId = Guid.NewGuid();
    private static readonly Guid ManagerOpticalId = Guid.NewGuid();

    private static readonly MediaAuthorizationPolicy Policy = new(BuildCache());

    private static readonly RealtimeCallers MemberCallers = new(Policy, Mock.Of<IGuestGrants>());

    private static UserCache BuildCache()
    {
        UserCache cache = new();
        cache.AddUser(UserWith(OwnerId, owner: true));
        cache.AddUser(UserWith(ManagerViewerId, manage: true, allowed: true));
        cache.AddUser(UserWith(ViewerId, allowed: true));
        cache.AddUser(UserWith(ManagerOnlyId, manage: true));
        cache.AddUser(UserWith(OpticalOnlyId, optical: true));
        cache.AddUser(UserWith(NoFlagsId));
        cache.AddUser(UserWith(ViewerOpticalId, allowed: true, optical: true));
        cache.AddUser(UserWith(ManagerOpticalId, manage: true, allowed: true, optical: true));
        return cache;
    }

    private static User UserWith(
        Guid id,
        bool owner = false,
        bool manage = false,
        bool allowed = false,
        bool optical = false
    ) =>
        new()
        {
            Id = id,
            Owner = owner,
            Manage = manage,
            Allowed = allowed,
            OpticalAccess = optical,
            Name = "Test user",
            Email = "test@example.invalid",
        };

    // The base rules of RoomRights: the lowest tier that joins each room.
    private static List<(string Room, Tier Lowest)> BaseRules(Guid userId) =>
        [
            (RoomNames.User(userId), Tier.Viewer),
            (RoomNames.Device(DeviceId), Tier.Viewer),
            (RoomNames.Server, Tier.Viewer),
            (RoomNames.Page("/pages/home"), Tier.Viewer),
            (RoomNames.Analysis("job-1"), Tier.Viewer),
            (RoomNames.Dashboard, Tier.Manager),
            (RoomNames.DashboardResources, Tier.Manager),
            (RoomNames.DashboardLogs, Tier.Manager),
            (RoomNames.Ripper, Tier.Owner),
            (RoomNames.Drives, Tier.Owner),
            (RoomNames.Activity, Tier.Owner),
            (RoomNames.Job(7), Tier.Owner),
        ];

    private static List<string> Joined(RealtimeCaller? caller, Guid userId)
    {
        RoomRights rights = new([]);

        return BaseRules(userId)
            .Select(rule => rule.Room)
            .Where(room => caller is not null && rights.CanJoin(caller, room))
            .ToList();
    }

    private static List<string> BaseRuleJoins(Tier tier, Guid userId) =>
        BaseRules(userId)
            .Where(rule => tier >= rule.Lowest && tier != Tier.Nobody)
            .Select(rule => rule.Room)
            .ToList();

    private static RealtimeCaller? Connect(Guid userId) =>
        MemberCallers.Of(
            CallerContexts.Of(userId, http =>
                http.Request.QueryString = new($"?client_id={DeviceId}")
            )
        );

    public static TheoryData<Guid, Tier> Accounts =>
        new()
        {
            { OwnerId, Tier.Owner },
            { ManagerViewerId, Tier.Manager },
            { ViewerId, Tier.Viewer },
            { ManagerOnlyId, Tier.Nobody },
            { OpticalOnlyId, Tier.Nobody },
            { NoFlagsId, Tier.Nobody },
            { ViewerOpticalId, Tier.Viewer },
            { ManagerOpticalId, Tier.Manager },
        };

    [Theory]
    [MemberData(nameof(Accounts))]
    public void CanJoin_ForEachAccount_MatchesTheBaseRules(Guid userId, Tier tier)
    {
        Joined(Connect(userId), userId).Should().Equal(BaseRuleJoins(tier, userId));
    }

    public static TheoryData<Guid> AccountIds =>
        new()
        {
            OwnerId,
            ManagerViewerId,
            ViewerId,
            ManagerOnlyId,
            OpticalOnlyId,
            NoFlagsId,
            ViewerOpticalId,
            ManagerOpticalId,
        };

    private static readonly (string Room, string Key)[] KeyedRooms =
    [
        (RoomNames.Server, MediaPermissionKeys.ServerInfo),
        (RoomNames.Page("/pages/home"), MediaPermissionKeys.LibraryRead),
        (RoomNames.Analysis("job-1"), MediaPermissionKeys.MediaRead),
        (RoomNames.Dashboard, MediaPermissionKeys.LogsRead),
        (RoomNames.DashboardResources, MediaPermissionKeys.LogsRead),
        (RoomNames.DashboardLogs, MediaPermissionKeys.LogsRead),
        (RoomNames.Ripper, MediaPermissionKeys.ServerWorkload),
        (RoomNames.Drives, MediaPermissionKeys.ServerWorkload),
        (RoomNames.Activity, MediaPermissionKeys.ServerWorkload),
        (RoomNames.Job(7), MediaPermissionKeys.ServerWorkload),
    ];

    [Theory]
    [MemberData(nameof(AccountIds))]
    public void CanJoin_ForARoomWithAKey_IsWhetherTheCallerHoldsThatKey(Guid userId)
    {
        RealtimeCaller? caller = Connect(userId);
        List<string> holding = KeyedRooms
            .Where(entry => caller is not null && caller.Holds(entry.Key))
            .Select(entry => entry.Room)
            .ToList();
        List<string> keyed = KeyedRooms.Select(entry => entry.Room).ToList();

        Joined(caller, userId).Where(keyed.Contains).Should().Equal(holding);
    }

    [Theory]
    [MemberData(nameof(AccountIds))]
    public void RightsOf_ForEachAccount_IsExactlyTheCatalogKeysHoldsAnswers(Guid userId)
    {
        ClaimsPrincipal principal = CallerContexts.PrincipalOf(userId);

        Policy
            .RightsOf(principal)
            .Should()
            .BeEquivalentTo(
                MediaPermissionCatalog.Keys.Where(key => Policy.Holds(principal, key)).ToList()
            );
    }

    [Fact]
    public void CanJoin_ForAGuestHoldingEveryGrant_JoinsNoMemberRoom()
    {
        RealtimeCaller guest = RealtimeCaller.Guest(
            "grant-1",
            "group-7",
            GuestPermission.Grantable
        );

        Joined(guest, Guid.NewGuid()).Should().BeEmpty();
    }
}
