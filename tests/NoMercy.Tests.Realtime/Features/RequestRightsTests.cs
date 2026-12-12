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

using NoMercy.Authorization;
using NoMercy.Realtime.Callers;
using NoMercy.Realtime.Devices;
using NoMercy.Realtime.Features;
using NoMercy.Realtime.Playback;
using NoMercy.Realtime.Plugins;
using NoMercy.Realtime.Rooms;
using NoMercy.Realtime.Transfer;
using NoMercy.Realtime.Users;
using NoMercy.Rune.Realtime;
using Xunit;

namespace NoMercy.Tests.Realtime.Features;

[Trait("Category", "Unit")]
public sealed class RequestRightsTests
{
    private static readonly Guid Me = Guid.NewGuid();

    private static readonly (string Kind, string Event)[] Routed =
    [
        (RoomNames.DeviceKind, DeviceEvents.Hello),
        (RoomNames.DeviceKind, DeviceEvents.State),
        (RoomNames.DeviceKind, TransferEvents.Request),
        (RoomNames.DeviceKind, TransferEvents.Ack),
        (RoomNames.DeviceKind, TransferEvents.Fail),
        (RoomNames.DeviceKind, TransferEvents.Stopped),
        (RoomNames.UserKind, UserEvents.SettingChanged),
        .. PlaybackKind.Video.Methods.Keys.Select(name => (RoomNames.VideoSessionKind, name)),
        .. PlaybackKind.Music.Methods.Keys.Select(name => (RoomNames.MusicSessionKind, name)),
    ];

    public static TheoryData<string, string> RoutedRequests()
    {
        TheoryData<string, string> data = new();

        foreach ((string kind, string eventName) in Routed)
            data.Add(kind, eventName);

        return data;
    }

    private static Envelope Request(string kind, string eventName) =>
        new() { Topic = $"{kind}:{Me}", Event = eventName };

    [Theory]
    [MemberData(nameof(RoutedRequests))]
    public void KeyOf_ForARoutedRequest_NamesAViewerLevelKey(string kind, string eventName)
    {
        string? key = RequestRights.KeyOf(kind, eventName);

        MediaPermissionCatalog
            .All.Single(definition => definition.Key == key)
            .Level.Should()
            .Be(MediaPermissionLevel.Viewer);
    }

    private static readonly (string Kind, string Event, string Key)[] Expected =
    [
        (RoomNames.DeviceKind, "device.hello", MediaPermissionKeys.PlaybackRead),
        (RoomNames.DeviceKind, "device.state", MediaPermissionKeys.PlaybackRead),
        (RoomNames.DeviceKind, "transfer.request", MediaPermissionKeys.PlaybackStart),
        (RoomNames.DeviceKind, "transfer.ack", MediaPermissionKeys.PlaybackStart),
        (RoomNames.DeviceKind, "transfer.fail", MediaPermissionKeys.PlaybackStart),
        (RoomNames.DeviceKind, "transfer.stopped", MediaPermissionKeys.PlaybackStart),
        (RoomNames.UserKind, "setting.changed", MediaPermissionKeys.PlaybackControl),
        (RoomNames.VideoSessionKind, "video.SetTime", MediaPermissionKeys.HistoryWrite),
        (RoomNames.VideoSessionKind, "video.RemoveWatched", MediaPermissionKeys.HistoryWrite),
        (
            RoomNames.VideoSessionKind,
            "video.StartPlaybackCommand",
            MediaPermissionKeys.PlaybackStart
        ),
        (RoomNames.VideoSessionKind, "video.GetStateCommand", MediaPermissionKeys.PlaybackRead),
        (RoomNames.VideoSessionKind, "video.PlaybackCommand", MediaPermissionKeys.PlaybackControl),
        (
            RoomNames.VideoSessionKind,
            "video.ChangeDeviceCommand",
            MediaPermissionKeys.PlaybackStart
        ),
        (
            RoomNames.MusicSessionKind,
            "music.StartPlaybackCommand",
            MediaPermissionKeys.PlaybackStart
        ),
        (RoomNames.MusicSessionKind, "music.GetStateCommand", MediaPermissionKeys.PlaybackRead),
        (RoomNames.MusicSessionKind, "music.PlaybackCommand", MediaPermissionKeys.PlaybackControl),
        (RoomNames.MusicSessionKind, "music.CurrentTimeCommand", MediaPermissionKeys.PlaybackRead),
        (
            RoomNames.MusicSessionKind,
            "music.ReportPositionCommand",
            MediaPermissionKeys.PlaybackControl
        ),
        (
            RoomNames.MusicSessionKind,
            "music.ReportPositionAtCommand",
            MediaPermissionKeys.PlaybackControl
        ),
        (
            RoomNames.MusicSessionKind,
            "music.CurrentTimeForItemCommand",
            MediaPermissionKeys.PlaybackRead
        ),
        (
            RoomNames.MusicSessionKind,
            "music.ReportPositionForItemCommand",
            MediaPermissionKeys.PlaybackControl
        ),
        (
            RoomNames.MusicSessionKind,
            "music.CrossfadeStartCommand",
            MediaPermissionKeys.PlaybackControl
        ),
        (
            RoomNames.MusicSessionKind,
            "music.CrossfadeCompleteCommand",
            MediaPermissionKeys.PlaybackControl
        ),
        (
            RoomNames.MusicSessionKind,
            "music.CrossfadeCompleteAtCommand",
            MediaPermissionKeys.PlaybackControl
        ),
        (
            RoomNames.MusicSessionKind,
            "music.ChangeDeviceCommand",
            MediaPermissionKeys.PlaybackStart
        ),
        (
            RoomNames.MusicSessionKind,
            "music.ChangeVolumeCommand",
            MediaPermissionKeys.PlaybackControl
        ),
        (
            RoomNames.MusicSessionKind,
            "music.SetDeviceVolumeCommand",
            MediaPermissionKeys.PlaybackControl
        ),
    ];

    public static TheoryData<string, string, string> ExpectedKeys()
    {
        TheoryData<string, string, string> data = new();

        foreach ((string kind, string eventName, string key) in Expected)
            data.Add(kind, eventName, key);

        return data;
    }

    [Theory]
    [MemberData(nameof(ExpectedKeys))]
    public void KeyOf_ForARoutedRequest_IsExactlyItsNamedKey(
        string kind,
        string eventName,
        string expectedKey
    )
    {
        RequestRights.KeyOf(kind, eventName).Should().Be(expectedKey);
    }

    [Fact]
    public void KeyOf_TableOfExpectedKeys_CoversEveryRoutedRequestAndNoOther()
    {
        Expected.Select(entry => (entry.Kind, entry.Event)).Should().BeEquivalentTo(Routed);
    }

    [Fact]
    public void Knows_ForAPluginMessage_HasNoKeyBecauseItsRoomDecides()
    {
        RequestRights.Knows(RoomNames.PluginKind, PluginEvents.Send).Should().BeTrue();
        RequestRights.KeyOf(RoomNames.PluginKind, PluginEvents.Send).Should().BeNull();
    }

    [Theory]
    [InlineData(RoomNames.DeviceKind, DeviceEvents.Online)]
    [InlineData(RoomNames.DeviceKind, "transfer.bogus")]
    [InlineData(RoomNames.VideoSessionKind, "music.SetTime")]
    [InlineData(RoomNames.Dashboard, "x")]
    [InlineData("nothing", "x")]
    public void RefusalFor_AnUnknownRequest_IsRefusedWithNotFound(string kind, string eventName)
    {
        RealtimeCaller owner = RealtimeCaller.Member(Me, "device-1", TestRoles.Owner);

        RealtimeReply? refusal = RequestRights.RefusalFor(owner, Request(kind, eventName));

        refusal!.Status.Should().Be("refused");
        refusal.Problem!.Status.Should().Be(404);
    }

    [Theory]
    [MemberData(nameof(RoutedRequests))]
    public void RefusalFor_ARoutedRequestWithoutItsKey_IsRefusedWithForbidden(
        string kind,
        string eventName
    )
    {
        string key = RequestRights.KeyOf(kind, eventName)!;
        RealtimeCaller caller = RealtimeCaller.Member(Me, "device-1", TestRoles.ViewerWithout(key));

        RealtimeReply? refusal = RequestRights.RefusalFor(caller, Request(kind, eventName));

        refusal!.Problem!.Status.Should().Be(403);
    }

    [Theory]
    [MemberData(nameof(RoutedRequests))]
    public void RefusalFor_ARoutedRequestOfAViewer_IsNotRefused(string kind, string eventName)
    {
        RealtimeCaller viewer = RealtimeCaller.Member(Me, "device-1", TestRoles.Viewer);

        RequestRights.RefusalFor(viewer, Request(kind, eventName)).Should().BeNull();
    }
}
