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

using NoMercy.PluginSdk.Abstractions;

namespace NoMercy.Realtime.Playback;

/// <summary>One kind of shared playback: its room, its request events and the old hub method and guest permission each event stands for.</summary>
public sealed record PlaybackKind(
    string RoomKind,
    string EventPrefix,
    IReadOnlyDictionary<string, PlaybackMethod> Methods,
    string StateEvent
)
{
    public static readonly PlaybackKind Video = new(
        Rooms.RoomNames.VideoSessionKind,
        "video.",
        Named(
            "video.",
            ("SetTime", GuestPermission.HistoryWrite),
            ("RemoveWatched", GuestPermission.HistoryWrite),
            ("StartPlaybackCommand", GuestPermission.PlaybackStart),
            ("GetStateCommand", GuestPermission.PlaybackRead),
            ("PlaybackCommand", GuestPermission.PlaybackControl),
            ("ChangeDeviceCommand", GuestPermission.PlaybackStart)
        ),
        "VideoPlayerState"
    );

    public static readonly PlaybackKind Music = new(
        Rooms.RoomNames.MusicSessionKind,
        "music.",
        Named(
            "music.",
            ("StartPlaybackCommand", GuestPermission.PlaybackStart),
            ("GetStateCommand", GuestPermission.PlaybackRead),
            ("PlaybackCommand", GuestPermission.PlaybackControl),
            ("CurrentTimeCommand", GuestPermission.PlaybackRead),
            ("ReportPositionCommand", GuestPermission.PlaybackControl),
            ("ReportPositionAtCommand", GuestPermission.PlaybackControl),
            ("CurrentTimeForItemCommand", GuestPermission.PlaybackRead),
            ("ReportPositionForItemCommand", GuestPermission.PlaybackControl),
            ("CrossfadeStartCommand", GuestPermission.PlaybackControl),
            ("CrossfadeCompleteCommand", GuestPermission.PlaybackControl),
            ("CrossfadeCompleteAtCommand", GuestPermission.PlaybackControl),
            ("ChangeDeviceCommand", GuestPermission.PlaybackStart),
            ("ChangeVolumeCommand", GuestPermission.PlaybackControl),
            ("SetDeviceVolumeCommand", GuestPermission.PlaybackControl)
        ),
        "MusicPlayerState"
    );

    private static Dictionary<string, PlaybackMethod> Named(
        string prefix,
        params (string Name, string Permission)[] methods
    ) =>
        methods.ToDictionary(
            method => prefix + method.Name,
            method => new PlaybackMethod(method.Name, method.Permission)
        );
}
