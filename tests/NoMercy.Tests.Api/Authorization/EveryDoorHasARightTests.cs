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
using Microsoft.AspNetCore.SignalR;
using NoMercy.Authorization;
using NoMercy.Realtime;
using NoMercy.Realtime.Features;
using NoMercy.Realtime.Plugins;
using NoMercy.Realtime.Rooms;
using Xunit;

namespace NoMercy.Tests.Api.Authorization;

[Trait("Category", "Authorization")]
public sealed class EveryDoorHasARightTests
{
    private const string OldHubMember =
        "Old hub: admits every cached member on purpose, because a manage-only account holds no viewer right (decision of 2026-12-13)";

    private static readonly (string Reason, string[] Doors)[] MemberDoorGroups =
    [
        (
            OldHubMember,
            [
                "ConnectionHub.GetCountryFromContext",
                "ConnectionHub.GetLanguageFromContext",
                "ConnectionHub.Devices",
                "DeviceHub.DeclareCapabilities",
                "DeviceHub.GetDevices",
                "DeviceHub.WakeForMusic",
                "DeviceHub.WakeForVideo",
                "DeviceHub.CastToNearby",
                "DeviceHub.PendingNotices",
                "LiveTranscodeHub.SubscribeToSession",
                "LiveTranscodeHub.UnsubscribeFromSession",
                "LiveTranscodeHub.Heartbeat",
                "LiveTranscodeHub.ReportPlayhead",
                "LiveTranscodeHub.ReportBufferHealth",
                "LiveTranscodeHub.RequestPause",
                "LiveTranscodeHub.RequestResume",
                "VideoHub.SetTime",
                "VideoHub.RemoveWatched",
                "VideoHub.StartPlaybackCommand",
                "VideoHub.PlaybackCommand",
                "VideoHub.GetStateCommand",
                "VideoHub.ChangeDeviceCommand",
                "VideoHub.CastDeviceCommand",
                "MusicHub.StartPlaybackCommand",
                "MusicHub.GetStateCommand",
                "MusicHub.PlaybackCommand",
                "MusicHub.CurrentTimeCommand",
                "MusicHub.ReportPositionCommand",
                "MusicHub.ReportPositionAtCommand",
                "MusicHub.CurrentTimeForItemCommand",
                "MusicHub.ReportPositionForItemCommand",
                "MusicHub.GetServerTime",
                "MusicHub.CrossfadeStartCommand",
                "MusicHub.CrossfadeCompleteCommand",
                "MusicHub.CrossfadeCompleteAtCommand",
                "MusicHub.ChangeDeviceCommand",
                "MusicHub.ChangeVolumeCommand",
                "MusicHub.SetDeviceVolumeCommand",
            ]
        ),
        (
            "Old cast hub: relays to the caller's own Chromecast session; admits every cached member like the other old hubs",
            [
                "CastHub.GetChromeCasts",
                "CastHub.SelectChromecast",
                "CastHub.Launch",
                "CastHub.CastPlaylist",
                "CastHub.GetChromecastStatus",
                "CastHub.GetMediaStatus",
                "CastHub.Stop",
                "CastHub.Disconnect",
                "CastHub.Play",
                "CastHub.Pause",
                "CastHub.Time",
                "CastHub.Ended",
                "CastHub.Volume",
                "CastHub.Muted",
                "CastHub.Item",
                "CastHub.Playlist",
                "CastHub.SubtitleTracks",
                "CastHub.CurrentSubtitleTrack",
                "CastHub.AudioTracks",
                "CastHub.CurrentAudioTrack",
                "CastHub.GetPlayerState",
                "CastHub.PlayerState",
                "CastHub.SetAudioTrack",
                "CastHub.SetSubtitleTrack",
                "CastHub.SetPlaylistItem",
                "CastHub.SetVolume",
                "CastHub.SetMuted",
                "CastHub.SetSeek",
                "CastHub.SetNext",
                "CastHub.SetPrevious",
                "CastHub.SetPlay",
                "CastHub.SetPause",
                "CastHub.SetStop",
            ]
        ),
        (
            "Old hub: the method checks a named right in its body with Holds",
            ["DashboardHub.StartResources", "DashboardHub.StopResources", "RipperHub.GetDriveState"]
        ),
        (
            "Plugin hub: the plugin host resolves the caller's access to the plugin; leaving a group needs none",
            ["PluginHub.Subscribe", "PluginHub.Unsubscribe", "PluginHub.Send"]
        ),
        (
            "Realtime hub: RoomRights.CanJoin names a right per room kind and RequestRights one per request",
            ["RealtimeHub.Join", "RealtimeHub.Resync", "RealtimeHub.Send"]
        ),
        (
            "Realtime hub: leaving removes the caller's own connection from a room and grants nothing",
            ["RealtimeHub.Leave"]
        ),
    ];

    private static readonly IReadOnlyDictionary<string, string> MemberDoors = MemberDoorGroups
        .SelectMany(group => group.Doors.Select(door => (Door: door, group.Reason)))
        .ToDictionary(pair => pair.Door, pair => pair.Reason, StringComparer.Ordinal);

    private static readonly IReadOnlySet<string> NonKeyPolicies = new HashSet<string>(
        StringComparer.Ordinal
    )
    {
        RealtimePolicies.GuestOrMember,
    };

    private static readonly IReadOnlySet<(string Kind, string Event)> RequestsOfThePluginRoom =
        new HashSet<(string Kind, string Event)> { (RoomNames.PluginKind, PluginEvents.Send) };

    private static bool NamesARight(HubDoor door) =>
        door.Policies.Count > 0 && door.Policies.All(MediaPermissionCatalog.Contains);

    private static bool RequestIsDecided((string Kind, string Event) request) =>
        RequestRights.KeyOf(request.Kind, request.Event) switch
        {
            { } key => MediaPermissionCatalog.Contains(key),
            null => RequestsOfThePluginRoom.Contains(request),
        };

    private static List<string> DoorsWithoutARight(IEnumerable<HubDoor> doors) =>
        doors
            .Where(door => !NamesARight(door) && !MemberDoors.ContainsKey(door.Name))
            .Select(door => door.Name)
            .Order(StringComparer.Ordinal)
            .ToList();

    private static List<string> RequestsWithoutARight(
        IEnumerable<(string Kind, string Event)> requests
    ) =>
        requests
            .Where(request => !RequestIsDecided(request))
            .Select(request => $"{request.Kind}/{request.Event}")
            .Order(StringComparer.Ordinal)
            .ToList();

    private static List<string> RoomKindsWithoutARight() =>
        RoomNames
            .Kinds.Where(kind =>
                RoomKeys.Of(kind) switch
                {
                    { } key => !MediaPermissionCatalog.Contains(key),
                    null => !RoomKeys.DecidedByIdentityOrOwnRule.Contains(kind),
                }
            )
            .Order(StringComparer.Ordinal)
            .ToList();

    [Fact]
    public void HubScan_FindsTheOldHubsAndTheRealtimeHub()
    {
        HubDoors.All.Should().Contain(door => door.Name == "VideoHub.SetTime");
        HubDoors.All.Should().Contain(door => door.Name == "ConnectionHub.Devices");
        HubDoors.All.Should().Contain(door => door.Name == "RealtimeHub.Send");
        HubDoors.All.Should().NotContain(door => door.Method.Name == "OnConnectedAsync");
    }

    [Fact]
    public void EveryHubMethod_NamesACatalogRight_OrIsAListedDoor()
    {
        DoorsWithoutARight(HubDoors.All).Should().BeEmpty();
    }

    [Fact]
    public void ListedDoors_NameOnlyHubMethodsThatStillHaveNoRight()
    {
        HashSet<string> withoutARight = HubDoors
            .All.Where(door => !NamesARight(door))
            .Select(door => door.Name)
            .ToHashSet(StringComparer.Ordinal);

        MemberDoors.Keys.Where(name => !withoutARight.Contains(name)).Should().BeEmpty();
    }

    [Fact]
    public void EveryRealtimeRequest_NamesACatalogRight_OrIsDecidedByItsRoom()
    {
        RequestsWithoutARight(RequestRights.Known).Should().BeEmpty();
    }

    [Fact]
    public void EveryRoomKind_NamesACatalogRight_OrIsDecidedByIdentityOrItsOwnRule()
    {
        RoomKindsWithoutARight().Should().BeEmpty();
    }

    [Fact]
    public void EveryPolicyAHubNames_IsACatalogKey_OrAListedNonKeyPolicy()
    {
        List<string> unknown = HubDoors
            .All.SelectMany(door => door.Policies)
            .Distinct()
            .Where(policy => !MediaPermissionCatalog.Contains(policy))
            .Except(NonKeyPolicies)
            .ToList();

        unknown.Should().BeEmpty();
    }

    [Fact]
    public void Check_ReportsAHubMethodNoOneListedAndOneWithAnUnknownKey()
    {
        IReadOnlyList<HubDoor> planted = HubDoors.DoorsOf([typeof(PlantedHub)]);

        DoorsWithoutARight(planted)
            .Should()
            .BeEquivalentTo(["PlantedHub.Unlisted", "PlantedHub.NamesNoCatalogKey"]);
    }

    [Fact]
    public void Check_ReportsARequestWithoutAKey()
    {
        RequestsWithoutARight([("planted-kind", "planted.event")])
            .Should()
            .Equal("planted-kind/planted.event");
    }

    private sealed class PlantedHub : Hub
    {
        public Task Unlisted() => Task.CompletedTask;

        [Authorize(Policy = "planted.not.in.the.catalog")]
        public Task NamesNoCatalogKey() => Task.CompletedTask;

        [Authorize(Policy = MediaPermissionKeys.ServerInfo)]
        public Task Keyed() => Task.CompletedTask;
    }
}
