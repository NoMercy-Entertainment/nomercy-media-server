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

    [Fact]
    public void KeyOf_ForAPlaybackRequest_IsTheKeyItsMethodNames()
    {
        PlaybackMethod control = PlaybackKind.Music.Methods["music.PlaybackCommand"];

        RequestRights
            .KeyOf(RoomNames.MusicSessionKind, "music.PlaybackCommand")
            .Should()
            .Be(control.Permission)
            .And.Be(MediaPermissionKeys.PlaybackControl);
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
